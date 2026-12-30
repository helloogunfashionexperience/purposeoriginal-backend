using System.Net;

namespace PurposeOriginal.Api.Infrastructure.Email.Templates;

/// <summary>
/// The OFE emails, rendered when queued. Wording is a first draft for the team to adjust. Every value that came
/// from a person is HTML-encoded.
/// </summary>
public static class OfeEmails
{
    /// <summary>MOD-06: sent when a model application is submitted.</summary>
    public static EmailContent ApplicationReceived(string firstName, string editionName) => Build(
        subject: $"We've received your application for {editionName}",
        firstName,
        paragraphs:
        [
            $"Thank you for applying to walk at {editionName}. Your application, photos and walk video have reached us.",
            "Our team reviews every application. If you're shortlisted, we'll contact you on WhatsApp with the next steps.",
            "You don't need to apply again.",
        ]);

    /// <summary>MOD-07: sent when staff mark an application Selected.</summary>
    public static EmailContent ModelSelected(string firstName, string editionName, string whatsappUrl) => Build(
        subject: $"You've been selected for {editionName}",
        firstName,
        paragraphs:
        [
            $"Congratulations! You've been selected to walk at {editionName}.",
            "Join the selected models' WhatsApp group for rehearsals, fittings and everything else you need to know:",
        ],
        link: whatsappUrl,
        linkText: "Join the WhatsApp group");

    private static EmailContent Build(string subject, string firstName, string[] paragraphs, string? link = null, string? linkText = null)
    {
        var greeting = $"Hi {firstName},";
        var text = string.Join("\n\n", [greeting, .. paragraphs, .. link is null ? Array.Empty<string>() : [link], "Ogun Fashion Experience"]);

        var html = $"""
            <!DOCTYPE html>
            <html><body style="font-family: Arial, Helvetica, sans-serif; color: #1a1a1a; line-height: 1.5;">
            <p>{Encode(greeting)}</p>
            {string.Concat(paragraphs.Select(p => $"<p>{Encode(p)}</p>"))}
            {(link is null ? "" : $"<p><a href=\"{Encode(link)}\">{Encode(linkText ?? link)}</a></p>")}
            <p>Ogun Fashion Experience</p>
            </body></html>
            """;
        return new EmailContent(subject, html, text);
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
