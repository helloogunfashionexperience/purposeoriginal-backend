using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Mailing;

namespace PurposeOriginal.Api.Features.Subscribers.Dtos;

/// <summary>"Get OFE updates" on the public site.</summary>
public sealed record SubscribeRequest
{
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    public string? TurnstileToken { get; init; }
}

// ---------- Admin: mailing list ----------

/// <summary>Who to show. Volunteers, Models and Attendees are people who took part (in the edition, if one is given).</summary>
public enum MailingAudience { Everyone, Volunteers, Models, Attendees }

public record MailingListFilter
{
    /// <summary>Optional. With an edition, Everyone means anyone who volunteered, applied or holds a ticket for it.</summary>
    public Guid? EditionId { get; init; }
    public MailingAudience Audience { get; init; } = MailingAudience.Everyone;
    /// <summary>Part of the email address.</summary>
    [StringLength(254)] public string? Search { get; init; }
}

public sealed record MailingListQuery : MailingListFilter
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

/// <summary>Subscribed people only: someone who unsubscribed never appears in an audience.</summary>
public sealed record MailingListItemResponse(
    Guid Id, string Email, SubscriberSource Source, string? SourceEditionName, DateTime JoinedAt, DateTime ConsentAt);
