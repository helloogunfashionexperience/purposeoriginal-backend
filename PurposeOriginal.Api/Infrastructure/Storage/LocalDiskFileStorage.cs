using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Infrastructure.Storage;

/// <summary>
/// Development and tests: files in a local folder. View links point at /dev-files with an expiring, tamper-proof token,
/// so the dashboard gets the same kind of short-lived link it will get from R2.
/// </summary>
public sealed class LocalDiskFileStorage : IFileStorage
{
    public const string LinkPath = "/dev-files";
    private const string Purpose = "PurposeOriginal.LocalFileLinks";

    private readonly string _root;
    private readonly ITimeLimitedDataProtector _links;
    private readonly IHttpContextAccessor _http;

    public LocalDiskFileStorage(IOptions<StorageOptions> options, IHostEnvironment env, IDataProtectionProvider protection, IHttpContextAccessor http)
    {
        _root = Path.GetFullPath(Path.Combine(env.ContentRootPath, options.Value.Local.RootPath));
        _links = protection.CreateProtector(Purpose).ToTimeLimitedDataProtector();
        _http = http;
    }

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, ct);
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        File.Delete(PathFor(key));   // no error if the file is already gone
        return Task.CompletedTask;
    }

    public Uri GetReadUrl(string key, string contentType, TimeSpan lifetime)
    {
        var token = _links.Protect($"{key}|{contentType}", lifetime);
        var request = _http.HttpContext?.Request;
        var origin = request is null ? "https://localhost" : $"{request.Scheme}://{request.Host}";
        return new Uri($"{origin}{LinkPath}?token={Uri.EscapeDataString(token)}");
    }

    /// <summary>Serves a file for a valid, unexpired token from <see cref="GetReadUrl"/>; 404 otherwise.</summary>
    public IResult Serve(string? token)
    {
        string payload;
        try
        {
            payload = _links.Unprotect(token ?? "");
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return Results.NotFound();
        }

        var (key, contentType) = (payload[..payload.LastIndexOf('|')], payload[(payload.LastIndexOf('|') + 1)..]);
        var path = PathFor(key);
        return File.Exists(path) ? Results.File(path, contentType, enableRangeProcessing: true) : Results.NotFound();
    }

    /// <summary>The file's path, refusing anything that would land outside the root folder.</summary>
    private string PathFor(string key)
    {
        var path = Path.GetFullPath(Path.Combine(_root, key));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Storage key escapes the storage folder.", nameof(key));
        return path;
    }
}
