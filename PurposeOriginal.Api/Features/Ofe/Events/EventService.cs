using Microsoft.EntityFrameworkCore;
using Npgsql;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Events.Dtos;
using PurposeOriginal.Api.Features.Ofe.Volunteers;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Events;

/// <summary>OFE editions: the public "current edition" rule and the admin Editions screens.</summary>
public sealed class EventService(AppDbContext db, TimeProvider time, IAdminActionLog actionLog, PublicImageService images)
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------- Public ----------

    /// <summary>
    /// The Published edition that hasn't ended yet (earliest first); otherwise the most recently ended Published one.
    /// </summary>
    public async Task<EventResponse?> GetCurrentAsync(CancellationToken ct = default)
    {
        var now = Now;
        var published = WithPage(db.Events.AsNoTracking()).Where(e => e.Status == EventStatus.Published);

        var next = await published.Where(e => e.EndsAt > now).OrderBy(e => e.StartsAt).FirstOrDefaultAsync(ct)
                   ?? await published.OrderByDescending(e => e.EndsAt).FirstOrDefaultAsync(ct);
        return next?.ToResponse(now, images);
    }

    /// <summary>Published editions only; a Draft looks the same as a missing one (404).</summary>
    public async Task<EventResponse?> GetPublishedBySlugAsync(string slug, CancellationToken ct = default)
    {
        var e = await WithPage(db.Events.AsNoTracking())
            .FirstOrDefaultAsync(x => x.Slug == slug && x.Status == EventStatus.Published, ct);
        return e?.ToResponse(Now, images);
    }

    /// <summary>The archive (OFE-04): Published editions that have ended, newest first.</summary>
    public async Task<IReadOnlyList<ArchivedEditionResponse>> ListPastAsync(CancellationToken ct = default)
    {
        var now = Now;
        var rows = await db.Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.EndsAt <= now)
            .OrderByDescending(e => e.StartsAt)
            .Select(e => new
            {
                e.Slug, e.Name, e.Theme, e.StartsAt, e.EndsAt, e.Venue, e.Cover,
                AlbumCount = e.GalleryAlbums.Count(a => a.IsPublished && a.Photos.Any()),
            })
            .ToListAsync(ct);
        return rows.Select(r => new ArchivedEditionResponse(
            r.Slug, r.Name, r.Theme, r.StartsAt, r.EndsAt, r.Venue, images.ToResponse(r.Cover), r.AlbumCount)).ToList();
    }

    /// <summary>Everything the public edition page shows. Split queries: each list is loaded on its own.</summary>
    private static IQueryable<Event> WithPage(IQueryable<Event> events) => events
        .Include(e => e.Departments.Where(d => d.IsActive))
        .Include(e => e.Castings)
        .Include(e => e.TicketTypes)
        .Include(e => e.ProgrammeItems)
        .Include(e => e.People)
        .Include(e => e.Sponsors)
        .AsSplitQuery();

    // ---------- Admin ----------

    public async Task<IReadOnlyList<EditionListItemResponse>> ListAsync(CancellationToken ct = default) =>
        (await db.Events.AsNoTracking().OrderByDescending(e => e.StartsAt).ToListAsync(ct))
            .Select(e => e.ToListItem()).ToList();

    public async Task<ServiceResult<EditionResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var e = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null ? ServiceError.NotFound("Edition") : e.ToEditionResponse(Now);
    }

    public async Task<ServiceResult<EditionResponse>> CreateAsync(CreateEditionRequest request, CancellationToken ct = default)
    {
        var slug = request.Slug.Trim();
        var error = ValidateDetails(slug, request.StartsAt, request.EndsAt);
        if (error is not null) return error;

        if (await db.Events.AnyAsync(e => e.Slug == slug, ct))
            return SlugTaken(slug);

        var e = new Event
        {
            Slug = slug,
            Name = request.Name.Trim(),
            StartsAt = request.StartsAt.UtcDateTime,
            EndsAt = request.EndsAt.UtcDateTime,
            Venue = Clean(request.Venue),
            MapUrl = Clean(request.MapUrl),
            // Media, Protocol, Ushering, Backstage support, Other: switched off until staff add each WhatsApp link.
            Departments = DefaultDepartments.Create(),
            // The model call; staff set its age range and selected-models WhatsApp link on the casting settings.
            Castings = [new Casting { Title = $"{request.Name.Trim()} casting" }],
        };
        db.Events.Add(e);
        if (!await TrySaveAsync(ct)) return SlugTaken(slug);

        actionLog.Write("EditionCreated", nameof(Event), e.Id, new { e.Slug });
        return e.ToEditionResponse(Now);
    }

    public async Task<ServiceResult<EditionResponse>> UpdateAsync(Guid id, UpdateEditionRequest request, CancellationToken ct = default)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return ServiceError.NotFound("Edition");

        var slug = request.Slug.Trim();
        var error = ValidateDetails(slug, request.StartsAt, request.EndsAt);
        if (error is not null) return error;

        if (slug != e.Slug)
        {
            if (e.PublishedAt is not null)
                return ServiceError.Validation("slug", "The link can't change once the edition has been published.");
            if (await db.Events.AnyAsync(x => x.Slug == slug && x.Id != id, ct))
                return SlugTaken(slug);
        }

        e.Slug = slug;
        e.Name = request.Name.Trim();
        e.StartsAt = request.StartsAt.UtcDateTime;
        e.EndsAt = request.EndsAt.UtcDateTime;
        e.Venue = Clean(request.Venue);
        e.MapUrl = Clean(request.MapUrl);
        if (!await TrySaveAsync(ct)) return SlugTaken(slug);

        actionLog.Write("EditionUpdated", nameof(Event), e.Id, new { e.Slug });
        return e.ToEditionResponse(Now);
    }

    public async Task<ServiceResult<EditionResponse>> UpdateFormDatesAsync(Guid id, UpdateFormDatesRequest request, CancellationToken ct = default)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return ServiceError.NotFound("Edition");

        var errors = new Dictionary<string, string[]>();
        CheckWindow(errors, "volunteering", request.VolunteeringOpensAt, request.VolunteeringClosesAt);
        CheckWindow(errors, "casting", request.CastingOpensAt, request.CastingClosesAt);
        CheckWindow(errors, "registration", request.RegistrationOpensAt, request.RegistrationClosesAt);
        if (errors.Count > 0) return ServiceError.Validation(errors);

        e.VolunteeringOpensAt = request.VolunteeringOpensAt?.UtcDateTime;
        e.VolunteeringClosesAt = request.VolunteeringClosesAt?.UtcDateTime;
        e.CastingOpensAt = request.CastingOpensAt?.UtcDateTime;
        e.CastingClosesAt = request.CastingClosesAt?.UtcDateTime;
        e.RegistrationOpensAt = request.RegistrationOpensAt?.UtcDateTime;
        e.RegistrationClosesAt = request.RegistrationClosesAt?.UtcDateTime;
        await db.SaveChangesAsync(ct);

        actionLog.Write("EditionFormDatesChanged", nameof(Event), e.Id, new
        {
            e.VolunteeringOpensAt, e.VolunteeringClosesAt,
            e.CastingOpensAt, e.CastingClosesAt,
            e.RegistrationOpensAt, e.RegistrationClosesAt,
        });
        return e.ToEditionResponse(Now);
    }

    public async Task<ServiceResult<EditionResponse>> SetPublishedAsync(Guid id, bool publish, CancellationToken ct = default)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return ServiceError.NotFound("Edition");

        e.Status = publish ? EventStatus.Published : EventStatus.Draft;
        if (publish) e.PublishedAt ??= Now;
        await db.SaveChangesAsync(ct);

        actionLog.Write(publish ? "EditionPublished" : "EditionUnpublished", nameof(Event), e.Id, new { e.Slug });
        return e.ToEditionResponse(Now);
    }

    // ---------- Helpers ----------

    private static ServiceError? ValidateDetails(string slug, DateTimeOffset startsAt, DateTimeOffset endsAt)
    {
        var errors = new Dictionary<string, string[]>();
        if (EditionRules.ReservedSlugs.Contains(slug))
            errors["slug"] = [$"\"{slug}\" is reserved. Choose another link, e.g. ofe-2027."];
        if (endsAt <= startsAt)
            errors["endsAt"] = ["The event must end after it starts."];
        return errors.Count > 0 ? ServiceError.Validation(errors) : null;
    }

    private static void CheckWindow(Dictionary<string, string[]> errors, string form, DateTimeOffset? opensAt, DateTimeOffset? closesAt)
    {
        if (closesAt is null) return;
        if (opensAt is null)
            errors[$"{form}ClosesAt"] = ["Set an open date before a close date."];
        else if (closesAt <= opensAt)
            errors[$"{form}ClosesAt"] = ["The close date must be after the open date."];
    }

    private static ServiceError SlugTaken(string slug) =>
        ServiceError.Conflict($"Another edition already uses the link \"{slug}\".");

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Saves; returns false on a unique-index clash (two admins creating the same slug at once).</summary>
    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }
}
