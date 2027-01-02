using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>
/// The gallery: albums of photos per edition, tagged by category. The public sees published albums with at least one
/// photo, on Published editions only.
/// </summary>
public sealed class GalleryService(AppDbContext db, PublicImageService images, IAdminActionLog actionLog)
{
    // ---------- Public ----------

    public async Task<GalleryResponse?> GetPublicGalleryAsync(string slug, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking()
            .Where(e => e.Slug == slug && e.Status == EventStatus.Published)
            .Select(e => new { e.Id, e.Slug, e.Name })
            .FirstOrDefaultAsync(ct);
        if (edition is null) return null;

        var albums = await AlbumSummaries(db.GalleryAlbums.AsNoTracking()
                .Where(a => a.EventId == edition.Id && a.IsPublished && a.Photos.Any()))
            .ToListAsync(ct);
        return new GalleryResponse(edition.Slug, edition.Name, albums
            .Select(a => new GalleryAlbumSummaryResponse(a.Id, a.Title, a.Category, images.ToResponse(a.Cover), a.PhotoCount))
            .ToList());
    }

    public async Task<GalleryAlbumResponse?> GetPublicAlbumAsync(Guid albumId, CancellationToken ct = default)
    {
        var album = await db.GalleryAlbums.AsNoTracking()
            .Include(a => a.Event)
            .Include(a => a.Photos)
            .FirstOrDefaultAsync(a => a.Id == albumId && a.IsPublished && a.Event.Status == EventStatus.Published, ct);
        if (album is null) return null;

        return new GalleryAlbumResponse(album.Id, album.Title, album.Category, album.Event.Slug, album.Event.Name,
            Ordered(album.Photos).Select(p => new GalleryPhotoResponse(p.Id, images.ToResponse(p.Image)!, p.Caption, p.AltText)).ToList());
    }

    // ---------- Admin: albums ----------

    public async Task<ServiceResult<IReadOnlyList<AdminGalleryAlbumResponse>>> ListAlbumsAsync(Guid editionId, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == editionId, ct)) return ServiceError.NotFound("Edition");

        var albums = await AlbumSummaries(db.GalleryAlbums.AsNoTracking().Where(a => a.EventId == editionId)).ToListAsync(ct);
        return albums.Select(a => new AdminGalleryAlbumResponse(
            a.Id, editionId, a.Title, a.Category, a.IsPublished, a.SortOrder, a.PhotoCount, images.ToResponse(a.Cover))).ToList();
    }

    public async Task<ServiceResult<AdminGalleryAlbumDetailResponse>> GetAlbumAsync(Guid id, CancellationToken ct = default)
    {
        var album = await db.GalleryAlbums.AsNoTracking().Include(a => a.Photos).FirstOrDefaultAsync(a => a.Id == id, ct);
        return album is null ? ServiceError.NotFound("Album") : ToDetail(album);
    }

    public async Task<ServiceResult<AdminGalleryAlbumDetailResponse>> CreateAlbumAsync(
        Guid editionId, SaveGalleryAlbumRequest request, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == editionId, ct)) return ServiceError.NotFound("Edition");
        if (!Enum.IsDefined(request.Category)) return InvalidCategory();

        var album = new GalleryAlbum
        {
            EventId = editionId,
            Title = request.Title.Trim(),
            Category = request.Category,
            IsPublished = request.IsPublished,
            SortOrder = request.SortOrder ?? await EditionContentService.NextSortOrderAsync(
                db.GalleryAlbums.Where(a => a.EventId == editionId).Select(a => a.SortOrder), ct),
        };
        db.GalleryAlbums.Add(album);
        await db.SaveChangesAsync(ct);

        actionLog.Write("GalleryAlbumCreated", nameof(GalleryAlbum), album.Id, new { EditionId = editionId, album.IsPublished });
        return ToDetail(album);
    }

    public async Task<ServiceResult<AdminGalleryAlbumDetailResponse>> UpdateAlbumAsync(
        Guid id, SaveGalleryAlbumRequest request, CancellationToken ct = default)
    {
        var album = await db.GalleryAlbums.Include(a => a.Photos).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (album is null) return ServiceError.NotFound("Album");
        if (!Enum.IsDefined(request.Category)) return InvalidCategory();

        var wasPublished = album.IsPublished;
        album.Title = request.Title.Trim();
        album.Category = request.Category;
        album.IsPublished = request.IsPublished;
        if (request.SortOrder is { } order) album.SortOrder = order;
        await db.SaveChangesAsync(ct);

        actionLog.Write(wasPublished == album.IsPublished ? "GalleryAlbumUpdated"
            : album.IsPublished ? "GalleryAlbumPublished" : "GalleryAlbumUnpublished", nameof(GalleryAlbum), album.Id);
        return ToDetail(album);
    }

    /// <summary>Deletes the album, its photos and their files.</summary>
    public async Task<bool> DeleteAlbumAsync(Guid id, CancellationToken ct = default)
    {
        var album = await db.GalleryAlbums.Include(a => a.Photos).FirstOrDefaultAsync(a => a.Id == id, ct);
        if (album is null) return false;

        var files = album.Photos.Select(p => p.Image).ToList();
        db.GalleryPhotos.RemoveRange(album.Photos);
        db.GalleryAlbums.Remove(album);
        await db.SaveChangesAsync(ct);
        await images.DeleteQuietlyAsync(files);

        actionLog.Write("GalleryAlbumDeleted", nameof(GalleryAlbum), id, new { Photos = files.Count });
        return true;
    }

    // ---------- Admin: photos ----------

    public async Task<ServiceResult<AdminGalleryPhotoResponse>> AddPhotoAsync(
        Guid albumId, GalleryPhotoUploadRequest request, CancellationToken ct = default)
    {
        var album = await db.GalleryAlbums.AsNoTracking().FirstOrDefaultAsync(a => a.Id == albumId, ct);
        if (album is null) return ServiceError.NotFound("Album");

        var saved = await images.SaveAsync(request.File, EditionContentService.Folder(album.EventId, $"gallery/{album.Id:N}"),
            PublicImageService.LargeSide, ct);
        if (!saved.IsSuccess) return saved.Error!;

        var photo = new GalleryPhoto
        {
            AlbumId = album.Id,
            Image = saved.Value!,
            Caption = TextInput.Clean(request.Caption),
            AltText = TextInput.Clean(request.AltText),
            SortOrder = await EditionContentService.NextSortOrderAsync(
                db.GalleryPhotos.Where(p => p.AlbumId == album.Id).Select(p => p.SortOrder), ct),
        };
        db.GalleryPhotos.Add(photo);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            await images.DeleteQuietlyAsync(photo.Image);   // e.g. the album was deleted meanwhile
            throw;
        }

        actionLog.Write("GalleryPhotoAdded", nameof(GalleryPhoto), photo.Id, new { AlbumId = album.Id });
        return ToAdmin(photo);
    }

    public async Task<ServiceResult<AdminGalleryPhotoResponse>> UpdatePhotoAsync(
        Guid id, UpdateGalleryPhotoRequest request, CancellationToken ct = default)
    {
        var photo = await db.GalleryPhotos.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (photo is null) return ServiceError.NotFound("Photo");

        photo.Caption = TextInput.Clean(request.Caption);
        photo.AltText = TextInput.Clean(request.AltText);
        photo.SortOrder = request.SortOrder;
        await db.SaveChangesAsync(ct);

        actionLog.Write("GalleryPhotoUpdated", nameof(GalleryPhoto), photo.Id);
        return ToAdmin(photo);
    }

    public async Task<bool> DeletePhotoAsync(Guid id, CancellationToken ct = default)
    {
        var photo = await db.GalleryPhotos.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (photo is null) return false;

        db.GalleryPhotos.Remove(photo);
        await db.SaveChangesAsync(ct);
        await images.DeleteQuietlyAsync(photo.Image);
        actionLog.Write("GalleryPhotoDeleted", nameof(GalleryPhoto), id, new { photo.AlbumId });
        return true;
    }

    // ---------- Helpers ----------

    private sealed record AlbumSummary(
        Guid Id, string Title, GalleryCategory Category, bool IsPublished, int SortOrder, int PhotoCount, StoredImage? Cover);

    /// <summary>Albums in display order, each with its photo count and first photo.</summary>
    private static IQueryable<AlbumSummary> AlbumSummaries(IQueryable<GalleryAlbum> albums) => albums
        .OrderBy(a => a.SortOrder).ThenBy(a => a.CreatedAt)
        .Select(a => new AlbumSummary(
            a.Id, a.Title, a.Category, a.IsPublished, a.SortOrder, a.Photos.Count,
            a.Photos.OrderBy(p => p.SortOrder).ThenBy(p => p.Id)
                .Select(p => new StoredImage { Key = p.Image.Key, ContentType = p.Image.ContentType, Width = p.Image.Width, Height = p.Image.Height })
                .FirstOrDefault()));

    private static IEnumerable<GalleryPhoto> Ordered(IEnumerable<GalleryPhoto> photos) =>
        photos.OrderBy(p => p.SortOrder).ThenBy(p => p.Id);

    private static ServiceError InvalidCategory() =>
        ServiceError.Validation("category", $"Choose one of: {string.Join(", ", Enum.GetNames<GalleryCategory>())}.");

    private AdminGalleryPhotoResponse ToAdmin(GalleryPhoto p) =>
        new(p.Id, images.ToResponse(p.Image)!, p.Caption, p.AltText, p.SortOrder);

    private AdminGalleryAlbumDetailResponse ToDetail(GalleryAlbum a) =>
        new(a.Id, a.EventId, a.Title, a.Category, a.IsPublished, a.SortOrder, Ordered(a.Photos).Select(ToAdmin).ToList());
}
