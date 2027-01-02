using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Features.Common;

namespace PurposeOriginal.Api.Features.Ofe.Content.Dtos;

/// <summary>Worked out from PublishedAt: null = Draft, in the future = Scheduled, otherwise Published.</summary>
public enum AnnouncementState { Draft, Scheduled, Published }

/// <summary>The edition an update is about; null on general OFE updates.</summary>
public sealed record AnnouncementEditionResponse(string Slug, string Name);

// ---------- Public ----------

public sealed record PublicAnnouncementQuery
{
    /// <summary>Only updates about this edition. Leave out for all updates.</summary>
    [StringLength(100)] public string? Edition { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 50)] public int PageSize { get; init; } = 12;
}

/// <summary><c>Excerpt</c> is the start of the first paragraph, for cards.</summary>
public sealed record AnnouncementListItemResponse(
    Guid Id, string Title, string Excerpt, ImageResponse? Image, DateTime PublishedAt, AnnouncementEditionResponse? Edition);

/// <summary><c>Body</c> is plain text; blank lines separate paragraphs.</summary>
public sealed record AnnouncementResponse(
    Guid Id, string Title, string Body, ImageResponse? Image, DateTime PublishedAt, AnnouncementEditionResponse? Edition);

// ---------- Admin ----------

public sealed record AdminAnnouncementQuery
{
    public Guid? EditionId { get; init; }
    public AnnouncementState? State { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed record AdminAnnouncementListItemResponse(
    Guid Id, string Title, Guid? EditionId, string? EditionName, AnnouncementState State, DateTime? PublishedAt,
    bool HasImage, DateTime UpdatedAt);

public sealed record AdminAnnouncementResponse(
    Guid Id, string Title, string Body, Guid? EditionId, string? EditionName, ImageResponse? Image,
    AnnouncementState State, DateTime? PublishedAt, DateTime CreatedAt, DateTime UpdatedAt);

/// <summary>
/// <c>PublishedAt</c>: null keeps it a draft; now publishes it; a future time schedules it. An update about an edition
/// stays hidden while that edition is a Draft. Add the image afterwards with PUT …/announcements/{id}/image.
/// </summary>
public sealed record SaveAnnouncementRequest
{
    /// <summary>The edition it's about; null for a general OFE update.</summary>
    public Guid? EditionId { get; init; }
    [Required, StringLength(200)] public required string Title { get; init; }
    [Required, StringLength(10000)] public required string Body { get; init; }
    public DateTimeOffset? PublishedAt { get; init; }
}
