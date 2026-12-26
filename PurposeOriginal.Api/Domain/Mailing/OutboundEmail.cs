using PurposeOriginal.Api.Domain.Common;

namespace PurposeOriginal.Api.Domain.Mailing;

/// <summary>
/// One email waiting to be sent (or sent). Queued in the same save as the form's data, so a failed form queues nothing.
/// The content is rendered when queued, so a later template change never alters an email already promised.
/// Sent rows are deleted after 30 days (they hold personal data).
/// </summary>
public class OutboundEmail : BaseEntity
{
    public string ToEmail { get; set; } = "";
    public string? ToName { get; set; }
    public EmailTemplate Template { get; set; }
    public string Subject { get; set; } = "";
    public string HtmlBody { get; set; } = "";
    public string TextBody { get; set; } = "";
    public OutboundEmailStatus Status { get; set; } = OutboundEmailStatus.Pending;
    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public string? LastError { get; set; }
    public DateTime? SentAt { get; set; }
}
