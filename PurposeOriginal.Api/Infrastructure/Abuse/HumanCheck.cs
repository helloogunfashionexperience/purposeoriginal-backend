using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Infrastructure.Abuse;

/// <summary>Bot protection for public forms. Each token works once, so the frontend fetches a fresh one per request.</summary>
public interface IHumanCheck
{
    Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct = default);
}

public sealed class TurnstileHumanCheck(HttpClient http, IOptions<TurnstileOptions> options, ILogger<TurnstileHumanCheck> logger)
    : IHumanCheck
{
    public async Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct = default)
    {
        var o = options.Value;
        if (!o.Enabled)
            return true;

        if (string.IsNullOrWhiteSpace(o.SecretKey))
        {
            logger.LogError("Turnstile is enabled but Turnstile:SecretKey is not set; rejecting the request.");
            return false;
        }
        if (string.IsNullOrWhiteSpace(token))
            return false;

        var form = new Dictionary<string, string> { ["secret"] = o.SecretKey, ["response"] = token };
        if (!string.IsNullOrEmpty(remoteIp))
            form["remoteip"] = remoteIp;

        try
        {
            using var response = await http.PostAsync(o.VerifyUrl, new FormUrlEncodedContent(form), ct);
            if (!response.IsSuccessStatusCode)
                return false;
            var body = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(ct);
            return body?.Success == true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Turnstile verification failed to reach Cloudflare.");
            return false;
        }
    }

    private sealed record SiteVerifyResponse([property: JsonPropertyName("success")] bool Success);
}
