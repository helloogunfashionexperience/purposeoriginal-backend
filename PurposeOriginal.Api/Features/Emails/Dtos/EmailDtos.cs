using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Mailing;

namespace PurposeOriginal.Api.Features.Emails.Dtos;

public sealed record OutboundEmailListQuery
{
    /// <summary>Default Failed: the emails that need someone to look at them.</summary>
    public OutboundEmailStatus Status { get; init; } = OutboundEmailStatus.Failed;
    public EmailTemplate? Template { get; init; }
    /// <summary>Part of the recipient's email address.</summary>
    [StringLength(254)] public string? Search { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

/// <summary>No message body: it can hold personal details, and staff only need to know what failed and why.</summary>
public sealed record OutboundEmailResponse(
    Guid Id, string ToEmail, string? ToName, EmailTemplate Template, string Subject, OutboundEmailStatus Status,
    int Attempts, string? LastError, DateTime NextAttemptAt, DateTime CreatedAt, DateTime? SentAt);

public sealed record RetryFailedEmailsResponse(int Retried);
