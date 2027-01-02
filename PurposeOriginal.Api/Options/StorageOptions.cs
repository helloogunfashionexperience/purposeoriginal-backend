namespace PurposeOriginal.Api.Options;

/// <summary>
/// Where uploaded files live. "Local" (development and tests): a folder on disk. "R2" (everywhere else): a private
/// Cloudflare R2 bucket. Env vars: Storage__Provider, Storage__R2__AccountId, Storage__R2__AccessKeyId,
/// Storage__R2__SecretAccessKey, Storage__R2__Bucket.
/// </summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    public string Provider { get; set; } = "R2";

    /// <summary>How long a staff view link works.</summary>
    public int ViewLinkMinutes { get; set; } = 15;

    public LocalStorageOptions Local { get; set; } = new();
    public R2StorageOptions R2 { get; set; } = new();

    /// <summary>Public images (logos, people's photos, gallery): a second, public bucket on the same R2 account.</summary>
    public PublicStorageOptions Public { get; set; } = new();

    public bool IsLocal => string.Equals(Provider, "Local", StringComparison.OrdinalIgnoreCase);
}

public sealed class LocalStorageOptions
{
    /// <summary>Relative paths are under the app's content root. Ignored by git.</summary>
    public string RootPath { get; set; } = "App_Data/uploads";
}

public sealed class R2StorageOptions
{
    public string? AccountId { get; set; }
    public string? AccessKeyId { get; set; }
    public string? SecretAccessKey { get; set; }
    public string? Bucket { get; set; }

    public bool HasCredentials =>
        !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(AccessKeyId) && !string.IsNullOrWhiteSpace(SecretAccessKey);

    public bool IsConfigured => HasCredentials && !string.IsNullOrWhiteSpace(Bucket);
}

/// <summary>
/// Where public images live. With R2: a bucket anyone can read, served at <see cref="BaseUrl"/> (a custom domain such as
/// https://media.example.com, or the bucket's r2.dev address). With Local: a folder served by the API at /media.
/// </summary>
public sealed class PublicStorageOptions
{
    public string? Bucket { get; set; }

    /// <summary>Public address of the bucket, without a trailing slash. Local storage defaults to the API's own /media.</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Folder for Local (relative to the content root; ignored by git).</summary>
    public string LocalRootPath { get; set; } = "App_Data/public-media";

    public bool IsConfiguredFor(R2StorageOptions r2) =>
        r2.HasCredentials && !string.IsNullOrWhiteSpace(Bucket) && !string.IsNullOrWhiteSpace(BaseUrl);
}
