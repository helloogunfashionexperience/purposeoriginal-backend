using System.Globalization;
using System.Net;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Infrastructure.Email.Templates;

/// <summary>The ticket email (TKT-05). Wording is a first draft for the team to adjust; every value from a person is HTML-encoded.</summary>
public static class TicketEmails
{
    public sealed record TicketDetails(
        string FirstName, string EditionName, DateTime StartsAt, string? Venue,
        string TicketTypeName, int Quantity, string Reference, string? ConfirmationUrl);

    public static EmailContent TicketIssued(TicketDetails d)
    {
        var tickets = d.Quantity == 1 ? $"your {d.TicketTypeName} ticket" : $"your {d.Quantity} {d.TicketTypeName} tickets";
        var when = LagosTime.ToLagos(d.StartsAt).ToString("dddd d MMMM yyyy, h:mm tt", CultureInfo.GetCultureInfo("en-GB"));
        var where = d.Venue ?? "Venue to be announced";

        string[] paragraphs =
        [
            $"Here are {tickets} for {d.EditionName}.",
            $"When: {when} (Lagos time)",
            $"Where: {where}",
            d.ConfirmationUrl is null
                ? $"Your booking reference is {d.Reference}. Keep this email: you'll need your ticket at the entrance."
                : "Open your tickets below and show each QR code at the entrance. Keep this email: the link is your ticket.",
        ];

        var greeting = $"Hi {d.FirstName},";
        var subject = d.Quantity == 1 ? $"Your ticket for {d.EditionName}" : $"Your tickets for {d.EditionName}";
        var text = string.Join("\n\n", [greeting, .. paragraphs, .. d.ConfirmationUrl is null ? Array.Empty<string>() : [d.ConfirmationUrl], "Ogun Fashion Experience"]);
        var html = $"""
            <!DOCTYPE html>
            <html><body style="font-family: Arial, Helvetica, sans-serif; color: #1a1a1a; line-height: 1.5;">
            <p>{Encode(greeting)}</p>
            {string.Concat(paragraphs.Select(p => $"<p>{Encode(p)}</p>"))}
            {(d.ConfirmationUrl is null ? "" : $"<p><a href=\"{Encode(d.ConfirmationUrl)}\">View your {(d.Quantity == 1 ? "ticket" : "tickets")}</a></p>")}
            <p>Ogun Fashion Experience</p>
            </body></html>
            """;
        return new EmailContent(subject, html, text);
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
