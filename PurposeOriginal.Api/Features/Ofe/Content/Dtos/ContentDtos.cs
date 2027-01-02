using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Features.Common;

namespace PurposeOriginal.Api.Features.Ofe.Content.Dtos;

// ---------- Public (inside the edition response) ----------

/// <summary>Times are UTC; show them in Lagos time.</summary>
public sealed record ProgrammeItemResponse(Guid Id, DateTime StartsAt, DateTime? EndsAt, string Title, string? Description, string? Location);

public sealed record PublicPersonResponse(
    Guid Id, string Name, EventPersonRole Role, string? Title, string? Bio, string? LinkUrl, ImageResponse? Photo);

/// <summary>Listed in the order staff set; group them by <c>Tier</c> in the order the tiers first appear.</summary>
public sealed record PublicSponsorResponse(Guid Id, string Name, string Tier, string? WebsiteUrl, ImageResponse? Logo);

// ---------- Admin: edition page text ----------

public sealed record EditionContentResponse(
    Guid EditionId, string? Theme, string? Description, string? Highlights, string? VideoUrl, ImageResponse? Cover);

/// <summary>Plain text; blank lines separate paragraphs. Send null or "" to clear a field.</summary>
public sealed record UpdateEditionContentRequest
{
    [StringLength(200)] public string? Theme { get; init; }
    [StringLength(5000)] public string? Description { get; init; }
    /// <summary>"How it went", for the archive once the edition is over.</summary>
    [StringLength(5000)] public string? Highlights { get; init; }
    /// <summary>A YouTube or Vimeo link.</summary>
    [Url, StringLength(2000)] public string? VideoUrl { get; init; }
}

// ---------- Admin: programme ----------

public sealed record SaveProgrammeItemRequest
{
    public required DateTimeOffset StartsAt { get; init; }
    public DateTimeOffset? EndsAt { get; init; }
    [Required, StringLength(200)] public required string Title { get; init; }
    [StringLength(1000)] public string? Description { get; init; }
    [StringLength(200)] public string? Location { get; init; }
}

// ---------- Admin: people ----------

public sealed record AdminPersonResponse(
    Guid Id, Guid EditionId, string Name, EventPersonRole Role, string? Title, string? Bio, string? LinkUrl,
    ImageResponse? Photo, int SortOrder);

/// <summary>Add the photo afterwards with PUT …/people/{id}/photo. <c>SortOrder</c>: lowest first; new people go last if omitted.</summary>
public sealed record SavePersonRequest
{
    [Required, StringLength(150)] public required string Name { get; init; }
    public required EventPersonRole Role { get; init; }
    [StringLength(200)] public string? Title { get; init; }
    [StringLength(1500)] public string? Bio { get; init; }
    [Url, StringLength(2000)] public string? LinkUrl { get; init; }
    [Range(0, 10_000)] public int? SortOrder { get; init; }
}

// ---------- Admin: sponsors ----------

public sealed record AdminSponsorResponse(
    Guid Id, Guid EditionId, string Name, string Tier, string? WebsiteUrl, ImageResponse? Logo, int SortOrder);

/// <summary>Add the logo afterwards with PUT …/sponsors/{id}/logo (PNG keeps a transparent background).</summary>
public sealed record SaveSponsorRequest
{
    [Required, StringLength(150)] public required string Name { get; init; }
    /// <summary>Free text, e.g. "Headline", "Gold", "Media partner".</summary>
    [Required, StringLength(50)] public required string Tier { get; init; }
    [Url, StringLength(2000)] public string? WebsiteUrl { get; init; }
    [Range(0, 10_000)] public int? SortOrder { get; init; }
}

// ---------- Mapping ----------

public static class ContentMappings
{
    public static ProgrammeItemResponse ToResponse(this ProgrammeItem p) =>
        new(p.Id, p.StartsAt, p.EndsAt, p.Title, p.Description, p.Location);

    public static AdminPersonResponse ToAdminResponse(this EventPerson p, PublicImageService images) =>
        new(p.Id, p.EventId, p.Name, p.Role, p.Title, p.Bio, p.LinkUrl, images.ToResponse(p.Photo), p.SortOrder);

    public static AdminSponsorResponse ToAdminResponse(this EventSponsor s, PublicImageService images) =>
        new(s.Id, s.EventId, s.Name, s.Tier, s.WebsiteUrl, images.ToResponse(s.Logo), s.SortOrder);
}
