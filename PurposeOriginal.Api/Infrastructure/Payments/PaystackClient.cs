using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Infrastructure.Payments;

/// <summary>A Paystack transaction as Paystack reports it. <see cref="Status"/> is e.g. success, failed, abandoned, ongoing.</summary>
public sealed record PaystackTransaction(string Reference, string Status, long AmountKobo, string Currency, string RawJson)
{
    public bool Succeeded => Status == "success";
}

public sealed class PaystackException(string message, Exception? inner = null) : Exception(message, inner);

public interface IPaystackClient
{
    bool IsConfigured { get; }

    /// <summary>Starts a payment; returns the checkout URL. Throws <see cref="PaystackException"/> if Paystack refuses or is unreachable.</summary>
    Task<string> InitializeAsync(string email, long amountKobo, string reference, string callbackUrl, CancellationToken ct = default);

    /// <summary>Asks Paystack how a payment went. Null if Paystack doesn't know the reference. Throws <see cref="PaystackException"/>.</summary>
    Task<PaystackTransaction?> VerifyAsync(string reference, CancellationToken ct = default);
}

public sealed class PaystackClient(HttpClient http, IOptions<PaystackOptions> options) : IPaystackClient
{
    public bool IsConfigured => options.Value.IsConfigured;

    public async Task<string> InitializeAsync(string email, long amountKobo, string reference, string callbackUrl, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Post, "transaction/initialize");
        request.Content = JsonContent.Create(new
        {
            email,
            amount = amountKobo.ToString(System.Globalization.CultureInfo.InvariantCulture),
            currency = "NGN",
            reference,
            callback_url = callbackUrl,
        });

        var body = await SendAsync(request, ct);
        var url = body?.Data?.GetProperty("authorization_url").GetString();
        return body is { Status: true } && !string.IsNullOrEmpty(url)
            ? url
            : throw new PaystackException($"Paystack didn't start the payment: {body?.Message}");
    }

    public async Task<PaystackTransaction?> VerifyAsync(string reference, CancellationToken ct = default)
    {
        using var request = Request(HttpMethod.Get, $"transaction/verify/{Uri.EscapeDataString(reference)}");
        var body = await SendAsync(request, ct, notFoundIsNull: true);
        if (body?.Data is not { } data || body.Status is false) return null;
        return ToTransaction(data);
    }

    /// <summary>Reads a transaction object from verify or from a webhook's <c>data</c>. Amount may arrive as a number or a string.</summary>
    public static PaystackTransaction ToTransaction(JsonElement data)
    {
        var amount = data.GetProperty("amount");
        return new PaystackTransaction(
            data.GetProperty("reference").GetString() ?? "",
            data.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "",
            amount.ValueKind == JsonValueKind.String ? long.Parse(amount.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : amount.GetInt64(),
            data.TryGetProperty("currency", out var c) ? c.GetString() ?? "" : "",
            data.GetRawText());
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        if (!IsConfigured) throw new PaystackException("Paystack:SecretKey is not set.");
        var request = new HttpRequestMessage(method, new Uri(new Uri(options.Value.BaseUrl), path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.SecretKey);
        return request;
    }

    private async Task<Envelope?> SendAsync(HttpRequestMessage request, CancellationToken ct, bool notFoundIsNull = false)
    {
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (notFoundIsNull && response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
            var body = await response.Content.ReadFromJsonAsync<Envelope>(ct);
            if (!response.IsSuccessStatusCode)
                throw new PaystackException($"Paystack answered {(int)response.StatusCode}: {body?.Message}");
            return body;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            throw new PaystackException("Paystack couldn't be reached.", ex);
        }
    }

    private sealed record Envelope(
        [property: JsonPropertyName("status")] bool Status,
        [property: JsonPropertyName("message")] string? Message,
        [property: JsonPropertyName("data")] JsonElement? Data);
}
