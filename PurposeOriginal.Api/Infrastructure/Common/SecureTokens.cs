using System.Security.Cryptography;

namespace PurposeOriginal.Api.Infrastructure.Common;

/// <summary>Unguessable random tokens: unsubscribe links, order and payment references, ticket QR codes.</summary>
public static class SecureTokens
{
    /// <summary>URL-safe Base64 of <paramref name="bytes"/> random bytes (32 bytes = 43 characters, 256 bits).</summary>
    public static string New(int bytes = 32) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// Upper-case hex of <paramref name="bytes"/> random bytes (16 bytes = 32 characters, 128 bits). Only letters and
    /// digits: safe in URLs, accepted by Paystack (which allows only letters, digits, -, . and =), and compact in a QR code.
    /// </summary>
    public static string Hex(int bytes = 16) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes));
}
