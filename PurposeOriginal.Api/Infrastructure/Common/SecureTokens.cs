using System.Security.Cryptography;

namespace PurposeOriginal.Api.Infrastructure.Common;

/// <summary>Unguessable random tokens (unsubscribe links now; order references and QR codes in milestone 4).</summary>
public static class SecureTokens
{
    /// <summary>URL-safe Base64 of <paramref name="bytes"/> random bytes (32 bytes = 43 characters, 256 bits).</summary>
    public static string New(int bytes = 32) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
