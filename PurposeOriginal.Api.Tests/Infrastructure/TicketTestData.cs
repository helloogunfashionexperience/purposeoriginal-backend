using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Features.Ofe.Tickets;
using PurposeOriginal.Api.Infrastructure.Payments;

namespace PurposeOriginal.Api.Tests.Infrastructure;

public static class TicketTestData
{
    public static string NewEmail(string prefix = "buyer") => $"{prefix}-{Guid.NewGuid():N}@example.com";

    /// <summary>A valid booking form body.</summary>
    public static Dictionary<string, object?> OrderForm(Guid ticketTypeId, string? email = null, int quantity = 1, bool keepMeUpdated = false) => new()
    {
        ["ticketTypeId"] = ticketTypeId,
        ["quantity"] = quantity,
        ["firstName"] = "Tolu",
        ["lastName"] = "Adeyemi",
        ["email"] = email ?? NewEmail(),
        ["phoneNumber"] = "0803 123 4567",
        ["keepMeUpdated"] = keepMeUpdated,
    };

    public static Task<HttpResponseMessage> OrderAsync(this HttpClient client, string slug, Dictionary<string, object?> form) =>
        client.PostAsJsonAsync($"/api/ofe/{slug}/ticket-orders", form);

    /// <summary>Books a paid type and returns the order reference and the Paystack payment reference.</summary>
    public static async Task<(string Reference, string PaymentReference)> ReservePaidAsync(
        this ApiFactory api, HttpClient client, TestEdition edition, int quantity = 1, string? email = null)
    {
        email ??= NewEmail();
        var response = await client.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId, email, quantity));
        response.EnsureSuccessStatusCode();
        var reference = (await response.ReadJsonAsync()).GetProperty("reference").GetString()!;
        return (reference, api.Paystack.LastCheckout(email).Reference);
    }

    public static byte[] ChargeSuccess(string paymentReference, object amount, string currency = "NGN") =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            @event = "charge.success",
            data = new { id = 302961, status = "success", reference = paymentReference, amount, currency, channel = "card" },
        });

    /// <summary>Posts a webhook signed the newer way (Paystack-Signature), or the legacy way when <paramref name="legacy"/>.</summary>
    public static Task<HttpResponseMessage> SendWebhookAsync(this ApiFactory api, HttpClient client, byte[] body,
        bool legacy = false, string? signature = null, DateTimeOffset? signedAt = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook")
        {
            Content = new ByteArrayContent(body) { Headers = { { "Content-Type", "application/json" } } },
        };
        if (legacy)
            request.Headers.Add("x-paystack-signature", signature ?? PaystackSignature.Sign(body, ApiFactory.PaystackSecretKey));
        else
            request.Headers.Add("Paystack-Signature", signature ?? PaystackSignature.SignTimestamped(
                body, ApiFactory.PaystackSigningSecret, signedAt ?? api.Clock.GetUtcNow()));
        return client.SendAsync(request);
    }

    public static Task<HttpResponseMessage> PayAsync(this ApiFactory api, HttpClient client, string paymentReference, long amountKobo) =>
        api.SendWebhookAsync(client, ChargeSuccess(paymentReference, amountKobo));

    public static async Task<int> ExpireHoldsAsync(this ApiFactory api)
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TicketOrderService>().ExpireHoldsAsync();
    }

    public static async Task<T> QueryAsync<T>(this ApiFactory api, Func<AppDbContext, Task<T>> query)
    {
        T result = default!;
        await api.WithDbAsync(async db => result = await query(db));
        return result;
    }

}
