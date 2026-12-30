namespace PurposeOriginal.Api.Options;

/// <summary>
/// Paystack. Env vars: Paystack__SecretKey (sk_test_... or sk_live_...) and, once the dashboard has one,
/// Paystack__WebhookSigningSecret (whsec_...). Without a secret key, paid tickets can't be sold (free ones still work).
/// </summary>
public sealed class PaystackOptions
{
    public const string Section = "Paystack";

    public string? SecretKey { get; set; }

    /// <summary>Signs the newer Paystack-Signature webhook header. Optional: without it, x-paystack-signature is checked.</summary>
    public string? WebhookSigningSecret { get; set; }

    public string BaseUrl { get; set; } = "https://api.paystack.co/";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SecretKey);
}
