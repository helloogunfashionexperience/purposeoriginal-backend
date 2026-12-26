using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;

namespace PurposeOriginal.Api.Infrastructure.Email;

/// <summary>Rendered email content. Templates arrive with the first email (milestone 3).</summary>
public sealed record EmailContent(string Subject, string HtmlBody, string TextBody);

/// <summary>
/// Queues an email in the caller's unit of work. It does NOT save: the row is written by the caller's own
/// SaveChangesAsync, together with the form's data, so a failed form never queues an email.
/// </summary>
public sealed class EmailQueue(AppDbContext db, TimeProvider time)
{
    public OutboundEmail Enqueue(string toEmail, string? toName, EmailTemplate template, EmailContent content)
    {
        var email = new OutboundEmail
        {
            ToEmail = toEmail.Trim(),
            ToName = toName,
            Template = template,
            Subject = content.Subject,
            HtmlBody = content.HtmlBody,
            TextBody = content.TextBody,
            NextAttemptAt = time.GetUtcNow().UtcDateTime,
        };
        db.OutboundEmails.Add(email);
        return email;
    }
}
