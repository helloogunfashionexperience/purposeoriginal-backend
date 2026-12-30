namespace PurposeOriginal.Api.Features.Common;

/// <summary>WhatsApp group links shown to volunteers and emailed to selected models: https WhatsApp links only.</summary>
public static class WhatsappLinks
{
    public const string Message = "Paste the group's WhatsApp invite link, e.g. https://chat.whatsapp.com/…";

    private static readonly HashSet<string> Hosts =
        new(["chat.whatsapp.com", "wa.me", "whatsapp.com", "www.whatsapp.com"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Null for an empty value; otherwise the trimmed link, or false when it isn't an https WhatsApp link.</summary>
    public static bool TryClean(string? value, out string? link)
    {
        link = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return link is null ||
               (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && Hosts.Contains(uri.Host));
    }
}
