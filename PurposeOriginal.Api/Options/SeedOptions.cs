namespace PurposeOriginal.Api.Options;

/// <summary>Env vars: Seed__AdminEmail, Seed__AdminPassword, Seed__ResetAdminPassword.</summary>
public sealed class SeedOptions
{
    public const string Section = "Seed";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminFirstName { get; set; } = "Super";
    public string AdminLastName { get; set; } = "Admin";

    /// <summary>Set to true for one restart to reset the Super admin's password (recovery while there is no "forgot password").</summary>
    public bool ResetAdminPassword { get; set; }

    /// <summary>Seeds a Draft OFE edition with placeholder dates. On in Development only by default.</summary>
    public bool SampleData { get; set; }
}
