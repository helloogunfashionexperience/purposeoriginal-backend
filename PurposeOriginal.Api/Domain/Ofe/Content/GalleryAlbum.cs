using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Content;

/// <summary>The gallery's tags (INFO-03).</summary>
public enum GalleryCategory
{
    Runway, Models, Designers, Exhibitions, Masterclasses, RedCarpet, BehindTheScenes, Audience, Vendors, Speakers,
}

/// <summary>A set of photos from one edition. Hidden until published, so staff can upload first.</summary>
public class GalleryAlbum : BaseEntity
{
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public string Title { get; set; } = "";
    public GalleryCategory Category { get; set; }
    public bool IsPublished { get; set; }
    public int SortOrder { get; set; }
    public List<GalleryPhoto> Photos { get; set; } = [];
}

public class GalleryPhoto : BaseEntity
{
    public Guid AlbumId { get; set; }
    public GalleryAlbum Album { get; set; } = null!;
    public StoredImage Image { get; set; } = null!;
    public string? Caption { get; set; }
    public string? AltText { get; set; }            // for screen readers
    public int SortOrder { get; set; }              // the first photo is the album's cover
}
