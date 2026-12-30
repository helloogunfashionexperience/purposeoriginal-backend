using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace PurposeOriginal.Api.Infrastructure.Payments;

/// <summary>
/// Checks that a webhook really came from Paystack. Two schemes, either is enough:
/// <list type="bullet">
/// <item><c>Paystack-Signature: t=…,v1=whk_…:hex</c> — HMAC-SHA512 of "t.body" with the webhook signing secret
/// (whsec_…); rejected if t is more than 5 minutes from now, so old events can't be replayed.</item>
/// <item><c>x-paystack-signature: hex</c> — HMAC-SHA512 of the body with the secret key (no timestamp).</item>
/// </list>
/// Comparisons are constant-time.
/// </summary>
public static class PaystackSignature
{
    public static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);

    public static bool IsValid(byte[] body, string? signatureHeader, string? legacyHeader,
        string? signingSecret, string? secretKey, DateTimeOffset now)
    {
        if (!string.IsNullOrEmpty(signingSecret) && !string.IsNullOrEmpty(signatureHeader)
            && IsValidTimestamped(body, signatureHeader, signingSecret, now))
            return true;

        return !string.IsNullOrEmpty(secretKey) && !string.IsNullOrEmpty(legacyHeader)
            && Matches(HMACSHA512.HashData(Encoding.UTF8.GetBytes(secretKey), body), legacyHeader.Trim());
    }

    private static bool IsValidTimestamped(byte[] body, string header, string secret, DateTimeOffset now)
    {
        long? t = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(','))
        {
            var i = part.IndexOf('=');
            if (i < 0) continue;
            var key = part[..i].Trim();
            var value = part[(i + 1)..].Trim();
            if (key == "t")
            {
                if (t is not null || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)) return false;
                t = seconds;
            }
            else if (key == "v1" && value.IndexOf(':') is var j and >= 0)
                signatures.Add(value[(j + 1)..]);
        }
        if (t is null || signatures.Count == 0) return false;
        if (Math.Abs(now.ToUnixTimeSeconds() - t.Value) > Tolerance.TotalSeconds) return false;

        var signed = Encoding.UTF8.GetBytes($"{t.Value.ToString(CultureInfo.InvariantCulture)}.").Concat(body).ToArray();
        var expected = HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), signed);
        return signatures.Any(s => Matches(expected, s));
    }

    private static bool Matches(byte[] expected, string hex)
    {
        if (hex.Length != 128) return false;
        byte[] given;
        try { given = Convert.FromHexString(hex); }
        catch (FormatException) { return false; }
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    /// <summary>For tests and tools: the x-paystack-signature value for a body.</summary>
    public static string Sign(byte[] body, string secretKey) =>
        Convert.ToHexStringLower(HMACSHA512.HashData(Encoding.UTF8.GetBytes(secretKey), body));

    /// <summary>For tests and tools: a Paystack-Signature header value for a body.</summary>
    public static string SignTimestamped(byte[] body, string signingSecret, DateTimeOffset at, string keyId = "whk_test")
    {
        var t = at.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var signed = Encoding.UTF8.GetBytes($"{t}.").Concat(body).ToArray();
        return $"t={t},v1={keyId}:{Convert.ToHexStringLower(HMACSHA512.HashData(Encoding.UTF8.GetBytes(signingSecret), signed))}";
    }
}
