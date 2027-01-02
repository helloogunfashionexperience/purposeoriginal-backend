using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Features.Common;

namespace PurposeOriginal.Api.Features.Ofe.Content.Dtos;

// ---------- Public ----------

/// <summary>An edition's published albums that have photos. Filter by <c>Category</c> on the page.</summary>
public sealed record GalleryResponse(string EditionSlug, string EditionName, IReadOnlyList<GalleryAlbumSummaryResponse> Albums);

/// <summary><c>Cover</c> is the album's first photo.</summary>
public sealed record GalleryAlbumSummaryResponse(Guid Id, string Title, GalleryCategory Category, ImageResponse? Cover, int PhotoCount);

public sealed record GalleryAlbumResponse(
    Guid Id, string Title, GalleryCategory Category, string EditionSlug, string EditionName,
    IReadOnlyList<GalleryPhotoResponse> Photos);

public sealed record GalleryPhotoResponse(Guid Id, ImageResponse Image, string? Caption, string? AltText);

// ---------- Admin ----------

public sealed record AdminGalleryAlbumResponse(
    Guid Id, Guid EditionId, string Title, GalleryCategory Category, bool IsPublished, int SortOrder,
    int PhotoCount, ImageResponse? Cover);

public sealed record AdminGalleryAlbumDetailResponse(
    Guid Id, Guid EditionId, string Title, GalleryCategory Category, bool IsPublished, int SortOrder,
    IReadOnlyList<AdminGalleryPhotoResponse> Photos);

public sealed record AdminGalleryPhotoResponse(Guid Id, ImageResponse Image, string? Caption, string? AltText, int SortOrder);

/// <summary>Albums start hidden (<c>isPublished: false</c>) so staff can upload first. Leave <c>sortOrder</c> out to add last / keep the position.</summary>
public sealed record SaveGalleryAlbumRequest
{
    [Required, StringLength(150)] public required string Title { get; init; }
    public required GalleryCategory Category { get; init; }
    public bool IsPublished { get; init; }
    [Range(0, 10_000)] public int? SortOrder { get; init; }
}

/// <summary>One photo per request (multipart): <c>file</c> plus optional <c>caption</c> and <c>altText</c>. Added last.</summary>
public sealed record GalleryPhotoUploadRequest
{
    [Required] public required IFormFile File { get; init; }
    [StringLength(300)] public string? Caption { get; init; }
    /// <summary>Describes the photo for screen readers, e.g. "Model in a green adire gown on the runway".</summary>
    [StringLength(300)] public string? AltText { get; init; }
}

/// <summary>The photo with the lowest <c>sortOrder</c> is the album's cover.</summary>
public sealed record UpdateGalleryPhotoRequest
{
    [StringLength(300)] public string? Caption { get; init; }
    [StringLength(300)] public string? AltText { get; init; }
    [Range(0, 100_000)] public required int SortOrder { get; init; }
}
