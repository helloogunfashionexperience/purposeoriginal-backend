namespace PurposeOriginal.Api.Options;

/// <summary>Cloudflare Turnstile (bot protection on public forms). Env vars: Turnstile__SecretKey, Turnstile__Enabled.</summary>
public sealed class TurnstileOptions
{
    public const string Section = "Turnstile";

    /// <summary>False skips the check (Development and tests). Production must keep it on.</summary>
    public bool Enabled { get; set; } = true;
    public string? SecretKey { get; set; }
    public string VerifyUrl { get; set; } = "https://challenges.cloudflare.com/turnstile/v0/siteverify";
}
