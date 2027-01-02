using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Infrastructure.Storage;

/// <summary>
/// Storage for images anyone may see (sponsor logos, people's photos, the gallery). Separate from
/// <see cref="IFileStorage"/>, which is private. Keys are random, so each file is stored once and cached forever.
/// </summary>
public interface IPublicFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default);

    /// <summary>Deletes the object; succeeds if it's already gone.</summary>
    Task DeleteAsync(string key, CancellationToken ct = default);

    Uri UrlFor(string key);
}

/// <summary>Development and tests: a folder served by the API at <see cref="RequestPath"/>.</summary>
public sealed class LocalPublicFileStorage(IOptions<StorageOptions> options, IHostEnvironment env, IHttpContextAccessor http)
    : IPublicFileStorage
{
    public const string RequestPath = "/media";

    public string Root { get; } = Path.GetFullPath(Path.Combine(env.ContentRootPath, options.Value.Public.LocalRootPath));

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        var path = PathFor(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await content.CopyToAsync(file, ct);
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        File.Delete(PathFor(key));
        return Task.CompletedTask;
    }

    public Uri UrlFor(string key)
    {
        var baseUrl = options.Value.Public.BaseUrl;
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            var request = http.HttpContext?.Request;
            baseUrl = (request is null ? "https://localhost" : $"{request.Scheme}://{request.Host}") + RequestPath;
        }
        return new Uri($"{baseUrl.TrimEnd('/')}/{key}");
    }

    private string PathFor(string key)
    {
        var path = Path.GetFullPath(Path.Combine(Root, key));
        if (!path.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Storage key escapes the storage folder.", nameof(key));
        return path;
    }
}

/// <summary>A public R2 bucket, read through its public address (custom domain or r2.dev).</summary>
public sealed class R2PublicFileStorage : IPublicFileStorage, IDisposable
{
    private readonly AmazonS3Client _s3;
    private readonly string _bucket;
    private readonly string _baseUrl;

    public R2PublicFileStorage(IOptions<StorageOptions> options)
    {
        var o = options.Value;
        if (!o.Public.IsConfiguredFor(o.R2))
            throw new InvalidOperationException(
                "Public images need Storage:R2:AccountId, AccessKeyId and SecretAccessKey, plus Storage:Public:Bucket and Storage:Public:BaseUrl.");
        _bucket = o.Public.Bucket!;
        _baseUrl = o.Public.BaseUrl!.TrimEnd('/');
        _s3 = R2FileStorage.CreateClient(o.R2);
    }

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        await _s3.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = key,
            InputStream = content,
            AutoCloseStream = false,
            ContentType = contentType,
            // Keys are never reused, so browsers and Cloudflare can keep a copy for a year.
            Headers = { CacheControl = "public, max-age=31536000, immutable" },
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true,
        }, ct);
    }

    public async Task DeleteAsync(string key, CancellationToken ct = default) =>
        await _s3.DeleteObjectAsync(_bucket, key, ct);

    public Uri UrlFor(string key) => new($"{_baseUrl}/{key}");

    public void Dispose() => _s3.Dispose();
}
