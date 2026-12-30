namespace PurposeOriginal.Api.Options;

/// <summary>Env vars: Tickets__HoldMinutes, Tickets__ConfirmationPageBaseUrl.</summary>
public sealed class TicketOptions
{
    public const string Section = "Tickets";

    /// <summary>How long a paid order holds its places while the buyer pays.</summary>
    public int HoldMinutes { get; set; } = 15;

    /// <summary>
    /// The public site's confirmation page, e.g. https://ogunfashionexperience.com/tickets. The order reference is
    /// appended (…/tickets/{reference}). Paystack returns buyers there, and ticket emails link to it.
    /// </summary>
    public string? ConfirmationPageBaseUrl { get; set; }

    public string? ConfirmationUrl(string reference) =>
        string.IsNullOrWhiteSpace(ConfirmationPageBaseUrl) ? null : $"{ConfirmationPageBaseUrl.TrimEnd('/')}/{reference}";
}
