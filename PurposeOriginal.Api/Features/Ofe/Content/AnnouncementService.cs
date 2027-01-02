using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Content;

/// <summary>OFE updates (OFE-05). Public once PublishedAt has passed and, if about an edition, that edition is Published.</summary>
public sealed class AnnouncementService(AppDbContext db, TimeProvider time, PublicImageService images, IAdminActionLog actionLog)
{
    private const int ExcerptLength = 280;
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------- Public ----------

    public async Task<ServiceResult<PagedResponse<AnnouncementListItemResponse>>> ListPublicAsync(
        PublicAnnouncementQuery query, CancellationToken ct = default)
    {
        var visible = Visible(Now);
        if (!string.IsNullOrWhiteSpace(query.Edition))
        {
            var slug = query.Edition.Trim();
            if (!await db.Events.AnyAsync(e => e.Slug == slug && e.Status == EventStatus.Published, ct))
                return ServiceError.NotFound("Edition");
            visible = visible.Where(a => a.Event!.Slug == slug);
        }

        var total = await visible.CountAsync(ct);
        var rows = await visible
            .OrderByDescending(a => a.PublishedAt).ThenByDescending(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(a => new { a.Id, a.Title, a.Body, a.Image, a.PublishedAt, EditionSlug = a.Event!.Slug, EditionName = a.Event.Name })
            .ToListAsync(ct);

        var items = rows.Select(r => new AnnouncementListItemResponse(
            r.Id, r.Title, Excerpt(r.Body), images.ToResponse(r.Image), r.PublishedAt!.Value,
            r.EditionSlug is null ? null : new AnnouncementEditionResponse(r.EditionSlug, r.EditionName))).ToList();
        return new PagedResponse<AnnouncementListItemResponse>(items, query.Page, query.PageSize, total);
    }

    public async Task<AnnouncementResponse?> GetPublicAsync(Guid id, CancellationToken ct = default)
    {
        var a = await Visible(Now).Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id, ct);
        return a is null
            ? null
            : new AnnouncementResponse(a.Id, a.Title, a.Body, images.ToResponse(a.Image), a.PublishedAt!.Value, EditionOf(a));
    }

    private IQueryable<Announcement> Visible(DateTime now) => db.Announcements.AsNoTracking()
        .Where(a => a.PublishedAt != null && a.PublishedAt <= now)
        .Where(a => a.EventId == null || a.Event!.Status == EventStatus.Published);

    /// <summary>The first paragraph, cut at a word boundary if it's long.</summary>
    internal static string Excerpt(string body)
    {
        var first = body.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? "";
        first = string.Join(' ', first.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (first.Length <= ExcerptLength) return first;

        var cut = first.LastIndexOf(' ', ExcerptLength);
        return first[..(cut > 0 ? cut : ExcerptLength)].TrimEnd(',', '.', ';', ':') + "…";
    }

    // ---------- Admin ----------

    /// <summary>Drafts and scheduled updates first (newest edit first), then published ones (newest first).</summary>
    public async Task<PagedResponse<AdminAnnouncementListItemResponse>> ListAsync(AdminAnnouncementQuery query, CancellationToken ct = default)
    {
        var now = Now;
        var q = db.Announcements.AsNoTracking();
        if (query.EditionId is { } editionId) q = q.Where(a => a.EventId == editionId);
        q = query.State switch
        {
            AnnouncementState.Draft => q.Where(a => a.PublishedAt == null),
            AnnouncementState.Scheduled => q.Where(a => a.PublishedAt > now),
            AnnouncementState.Published => q.Where(a => a.PublishedAt <= now),
            _ => q,
        };

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderBy(a => a.PublishedAt != null && a.PublishedAt <= now)
            .ThenByDescending(a => a.PublishedAt ?? a.UpdatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(a => new AdminAnnouncementListItemResponse(
                a.Id, a.Title, a.EventId, a.Event!.Name, AnnouncementState.Draft, a.PublishedAt, a.Image != null, a.UpdatedAt))
            .ToListAsync(ct);

        var items = rows.Select(r => r with { State = StateOf(r.PublishedAt, now) }).ToList();
        return new PagedResponse<AdminAnnouncementListItemResponse>(items, query.Page, query.PageSize, total);
    }

    public async Task<ServiceResult<AdminAnnouncementResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Announcements.AsNoTracking().Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id, ct);
        return a is null ? ServiceError.NotFound("Update") : ToAdmin(a);
    }

    public async Task<ServiceResult<AdminAnnouncementResponse>> CreateAsync(SaveAnnouncementRequest request, CancellationToken ct = default)
    {
        var a = new Announcement();
        if (await ApplyAsync(a, request, ct) is { } error) return error;
        db.Announcements.Add(a);
        await db.SaveChangesAsync(ct);

        actionLog.Write("AnnouncementCreated", nameof(Announcement), a.Id, new { a.EventId, a.PublishedAt });
        return ToAdmin(a);
    }

    public async Task<ServiceResult<AdminAnnouncementResponse>> UpdateAsync(Guid id, SaveAnnouncementRequest request, CancellationToken ct = default)
    {
        var a = await db.Announcements.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ServiceError.NotFound("Update");

        var wasPublishedAt = a.PublishedAt;
        if (await ApplyAsync(a, request, ct) is { } error) return error;
        await db.SaveChangesAsync(ct);

        actionLog.Write("AnnouncementUpdated", nameof(Announcement), a.Id,
            wasPublishedAt == a.PublishedAt ? null : new { From = wasPublishedAt, To = a.PublishedAt });
        return ToAdmin(a);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return false;

        db.Announcements.Remove(a);
        await db.SaveChangesAsync(ct);
        await images.DeleteQuietlyAsync(a.Image);
        actionLog.Write("AnnouncementDeleted", nameof(Announcement), id);
        return true;
    }

    public async Task<ServiceResult<AdminAnnouncementResponse>> SetImageAsync(Guid id, IFormFile file, CancellationToken ct = default)
    {
        var a = await db.Announcements.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ServiceError.NotFound("Update");

        var saved = await images.ReplaceAsync(file, "ofe/updates", PublicImageService.LargeSide, a.Image,
            img => { a.Image = img; db.Touch(a); }, () => db.SaveChangesAsync(ct), ct);
        if (!saved.IsSuccess) return saved.Error!;

        actionLog.Write("AnnouncementImageChanged", nameof(Announcement), a.Id);
        return ToAdmin(a);
    }

    public async Task<ServiceResult<AdminAnnouncementResponse>> RemoveImageAsync(Guid id, CancellationToken ct = default)
    {
        var a = await db.Announcements.Include(x => x.Event).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ServiceError.NotFound("Update");

        var old = a.Image;
        if (old is not null)
        {
            a.Image = null;
            db.Touch(a);
            await db.SaveChangesAsync(ct);
            await images.DeleteQuietlyAsync(old);
            actionLog.Write("AnnouncementImageRemoved", nameof(Announcement), a.Id);
        }
        return ToAdmin(a);
    }

    // ---------- Helpers ----------

    private async Task<ServiceError?> ApplyAsync(Announcement a, SaveAnnouncementRequest request, CancellationToken ct)
    {
        if (request.EditionId is { } editionId)
        {
            var edition = await db.Events.FirstOrDefaultAsync(e => e.Id == editionId, ct);
            if (edition is null) return ServiceError.Validation("editionId", "Choose an existing edition, or none for a general update.");
            a.Event = edition;
        }
        else
        {
            a.Event = null;
        }
        a.EventId = request.EditionId;
        a.Title = request.Title.Trim();
        a.Body = request.Body.Trim();
        a.PublishedAt = request.PublishedAt?.UtcDateTime;
        return null;
    }

    private static AnnouncementState StateOf(DateTime? publishedAt, DateTime now) =>
        publishedAt is null ? AnnouncementState.Draft
        : publishedAt > now ? AnnouncementState.Scheduled
        : AnnouncementState.Published;

    private static AnnouncementEditionResponse? EditionOf(Announcement a) =>
        a.Event is null ? null : new AnnouncementEditionResponse(a.Event.Slug, a.Event.Name);

    private AdminAnnouncementResponse ToAdmin(Announcement a) => new(
        a.Id, a.Title, a.Body, a.EventId, a.Event?.Name, images.ToResponse(a.Image),
        StateOf(a.PublishedAt, Now), a.PublishedAt, a.CreatedAt, a.UpdatedAt);
}
