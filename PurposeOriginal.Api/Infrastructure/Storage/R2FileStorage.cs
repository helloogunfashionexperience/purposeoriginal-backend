using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Infrastructure.Storage;

/// <summary>
/// A private Cloudflare R2 bucket through its S3-compatible API. Nothing in the bucket is public: staff read files
/// through presigned links that expire. Per Cloudflare's guidance for the .NET SDK, uploads turn off payload signing
/// and default checksums, which R2 doesn't support.
/// </summary>
public sealed class R2FileStorage : IFileStorage, IDisposable
{
    private readonly AmazonS3Client _s3;
    private readonly string _bucket;

    public R2FileStorage(IOptions<StorageOptions> options)
    {
        var r2 = options.Value.R2;
        if (!r2.IsConfigured)
            throw new InvalidOperationException(
                "Storage:Provider is R2 but Storage:R2:AccountId, AccessKeyId, SecretAccessKey or Bucket is missing.");

        _bucket = r2.Bucket!;
        _s3 = CreateClient(r2);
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
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true,
        }, ct);
    }

    public async Task DeleteAsync(string key, CancellationToken ct = default) =>
        await _s3.DeleteObjectAsync(_bucket, key, ct);   // S3 and R2 succeed for a missing key

    public Uri GetReadUrl(string key, string contentType, TimeSpan lifetime) =>
        new(_s3.GetPreSignedURL(new GetPreSignedUrlRequest
        {
            BucketName = _bucket,
            Key = key,
            Verb = HttpVerb.GET,
            Protocol = Protocol.HTTPS,
            Expires = DateTime.UtcNow.Add(lifetime),
            ResponseHeaderOverrides = { ContentType = contentType },
        }));

    /// <summary>An S3 client for the R2 account (both the private and the public bucket use it).</summary>
    internal static AmazonS3Client CreateClient(R2StorageOptions r2) => new(
        new BasicAWSCredentials(r2.AccessKeyId, r2.SecretAccessKey),
        new AmazonS3Config
        {
            ServiceURL = $"https://{r2.AccountId}.r2.cloudflarestorage.com",
            ForcePathStyle = true,
            AuthenticationRegion = "auto",
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        });

    public void Dispose() => _s3.Dispose();
}
