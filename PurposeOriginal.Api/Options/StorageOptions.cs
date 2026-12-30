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

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AccountId) && !string.IsNullOrWhiteSpace(AccessKeyId) &&
        !string.IsNullOrWhiteSpace(SecretAccessKey) && !string.IsNullOrWhiteSpace(Bucket);
}
