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
/// What an edition's public page shows (OFE-03, OFE-06): its text and cover, programme, people and sponsors.
/// Staff edit these on Draft and Published editions alike; the public sees them once the edition is Published.
/// </summary>
public sealed class EditionContentService(AppDbContext db, PublicImageService images, IAdminActionLog actionLog)
{
    // ---------- Text and cover ----------

    public async Task<ServiceResult<EditionContentResponse>> GetAsync(Guid editionId, CancellationToken ct = default)
    {
        var e = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.Id == editionId, ct);
        return e is null ? ServiceError.NotFound("Edition") : ToContent(e);
    }

    public async Task<ServiceResult<EditionContentResponse>> UpdateAsync(
        Guid editionId, UpdateEditionContentRequest request, CancellationToken ct = default)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == editionId, ct);
        if (e is null) return ServiceError.NotFound("Edition");

        e.Theme = TextInput.Clean(request.Theme);
        e.Description = TextInput.Clean(request.Description);
        e.Highlights = TextInput.Clean(request.Highlights);
        e.VideoUrl = TextInput.Clean(request.VideoUrl);
        await db.SaveChangesAsync(ct);

        actionLog.Write("EditionContentUpdated", nameof(Event), e.Id);
        return ToContent(e);
    }

    public async Task<ServiceResult<EditionContentResponse>> SetCoverAsync(Guid editionId, IFormFile file, CancellationToken ct = default)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == editionId, ct);
        if (e is null) return ServiceError.NotFound("Edition");

        var saved = await images.ReplaceAsync(file, Folder(e.Id, "cover"), PublicImageService.LargeSide, e.Cover,
            img => { e.Cover = img; db.Touch(e); }, () => db.SaveChangesAsync(ct), ct);
        if (!saved.IsSuccess) return saved.Error!;

        actionLog.Write("EditionCoverChanged", nameof(Event), e.Id);
        return ToContent(e);
    }

    public async Task<ServiceResult<EditionContentResponse>> RemoveCoverAsync(Guid editionId, CancellationToken ct = default)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == editionId, ct);
        if (e is null) return ServiceError.NotFound("Edition");

        var old = e.Cover;
        if (old is not null)
        {
            e.Cover = null;
            db.Touch(e);
            await db.SaveChangesAsync(ct);
            await images.DeleteQuietlyAsync(old);
            actionLog.Write("EditionCoverRemoved", nameof(Event), e.Id);
        }
        return ToContent(e);
    }

    private EditionContentResponse ToContent(Event e) =>
        new(e.Id, e.Theme, e.Description, e.Highlights, e.VideoUrl, images.ToResponse(e.Cover));

    // ---------- Programme ----------

    public async Task<ServiceResult<IReadOnlyList<ProgrammeItemResponse>>> ListProgrammeAsync(Guid editionId, CancellationToken ct = default)
    {
        if (!await EditionExistsAsync(editionId, ct)) return ServiceError.NotFound("Edition");
        var items = await db.ProgrammeItems.AsNoTracking()
            .Where(p => p.EventId == editionId)
            .OrderBy(p => p.StartsAt).ThenBy(p => p.Title)
            .ToListAsync(ct);
        return items.Select(p => p.ToResponse()).ToList();
    }

    public async Task<ServiceResult<ProgrammeItemResponse>> AddProgrammeItemAsync(
        Guid editionId, SaveProgrammeItemRequest request, CancellationToken ct = default)
    {
        if (!await EditionExistsAsync(editionId, ct)) return ServiceError.NotFound("Edition");
        if (CheckTimes(request) is { } error) return error;

        var item = new ProgrammeItem { EventId = editionId };
        Apply(item, request);
        db.ProgrammeItems.Add(item);
        await db.SaveChangesAsync(ct);

        actionLog.Write("ProgrammeItemAdded", nameof(ProgrammeItem), item.Id, new { EditionId = editionId });
        return item.ToResponse();
    }

    public async Task<ServiceResult<ProgrammeItemResponse>> UpdateProgrammeItemAsync(
        Guid id, SaveProgrammeItemRequest request, CancellationToken ct = default)
    {
        var item = await db.ProgrammeItems.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (item is null) return ServiceError.NotFound("Programme item");
        if (CheckTimes(request) is { } error) return error;

        Apply(item, request);
        await db.SaveChangesAsync(ct);

        actionLog.Write("ProgrammeItemUpdated", nameof(ProgrammeItem), item.Id);
        return item.ToResponse();
    }

    public async Task<bool> DeleteProgrammeItemAsync(Guid id, CancellationToken ct = default)
    {
        var deleted = await db.ProgrammeItems.Where(p => p.Id == id).ExecuteDeleteAsync(ct);
        if (deleted > 0) actionLog.Write("ProgrammeItemDeleted", nameof(ProgrammeItem), id);
        return deleted > 0;
    }

    private static ServiceError? CheckTimes(SaveProgrammeItemRequest request) =>
        request.EndsAt is { } ends && ends <= request.StartsAt
            ? ServiceError.Validation("endsAt", "The end time must be after the start time.")
            : null;

    private static void Apply(ProgrammeItem item, SaveProgrammeItemRequest request)
    {
        item.StartsAt = request.StartsAt.UtcDateTime;
        item.EndsAt = request.EndsAt?.UtcDateTime;
        item.Title = request.Title.Trim();
        item.Description = TextInput.Clean(request.Description);
        item.Location = TextInput.Clean(request.Location);
    }

    // ---------- People ----------

    public async Task<ServiceResult<IReadOnlyList<AdminPersonResponse>>> ListPeopleAsync(Guid editionId, CancellationToken ct = default)
    {
        if (!await EditionExistsAsync(editionId, ct)) return ServiceError.NotFound("Edition");
        var people = await db.EventPeople.AsNoTracking()
            .Where(p => p.EventId == editionId)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name)
            .ToListAsync(ct);
        return people.Select(p => p.ToAdminResponse(images)).ToList();
    }

    public async Task<ServiceResult<AdminPersonResponse>> AddPersonAsync(Guid editionId, SavePersonRequest request, CancellationToken ct = default)
    {
        if (!await EditionExistsAsync(editionId, ct)) return ServiceError.NotFound("Edition");
        if (!Enum.IsDefined(request.Role)) return ServiceError.Validation("role", "Choose Speaker, Designer, Performer or Mentor.");

        var person = new EventPerson
        {
            EventId = editionId,
            SortOrder = request.SortOrder ?? await NextSortOrderAsync(db.EventPeople.Where(p => p.EventId == editionId).Select(p => p.SortOrder), ct),
        };
        Apply(person, request);
        db.EventPeople.Add(person);
        await db.SaveChangesAsync(ct);

        actionLog.Write("EventPersonAdded", nameof(EventPerson), person.Id, new { EditionId = editionId, person.Role });
        return person.ToAdminResponse(images);
    }

    public async Task<ServiceResult<AdminPersonResponse>> UpdatePersonAsync(Guid id, SavePersonRequest request, CancellationToken ct = default)
    {
        var person = await db.EventPeople.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (person is null) return ServiceError.NotFound("Person");
        if (!Enum.IsDefined(request.Role)) return ServiceError.Validation("role", "Choose Speaker, Designer, Performer or Mentor.");

        Apply(person, request);
        if (request.SortOrder is { } order) person.SortOrder = order;
        await db.SaveChangesAsync(ct);

        actionLog.Write("EventPersonUpdated", nameof(EventPerson), person.Id);
        return person.ToAdminResponse(images);
    }

    public async Task<bool> DeletePersonAsync(Guid id, CancellationToken ct = default)
    {
        var person = await db.EventPeople.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (person is null) return false;

        db.EventPeople.Remove(person);
        await db.SaveChangesAsync(ct);
        await images.DeleteQuietlyAsync(person.Photo);
        actionLog.Write("EventPersonDeleted", nameof(EventPerson), id);
        return true;
    }

    public async Task<ServiceResult<AdminPersonResponse>> SetPersonPhotoAsync(Guid id, IFormFile file, CancellationToken ct = default)
    {
        var person = await db.EventPeople.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (person is null) return ServiceError.NotFound("Person");

        var saved = await images.ReplaceAsync(file, Folder(person.EventId, "people"), PublicImageService.PortraitSide, person.Photo,
            img => { person.Photo = img; db.Touch(person); }, () => db.SaveChangesAsync(ct), ct);
        if (!saved.IsSuccess) return saved.Error!;

        actionLog.Write("EventPersonPhotoChanged", nameof(EventPerson), person.Id);
        return person.ToAdminResponse(images);
    }

    public async Task<ServiceResult<AdminPersonResponse>> RemovePersonPhotoAsync(Guid id, CancellationToken ct = default)
    {
        var person = await db.EventPeople.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (person is null) return ServiceError.NotFound("Person");

        await RemoveImageAsync(person, person.Photo, () => person.Photo = null, ct);
        return person.ToAdminResponse(images);
    }

    private static void Apply(EventPerson person, SavePersonRequest request)
    {
        person.Name = request.Name.Trim();
        person.Role = request.Role;
        person.Title = TextInput.Clean(request.Title);
        person.Bio = TextInput.Clean(request.Bio);
        person.LinkUrl = TextInput.Clean(request.LinkUrl);
    }

    // ---------- Sponsors ----------

    public async Task<ServiceResult<IReadOnlyList<AdminSponsorResponse>>> ListSponsorsAsync(Guid editionId, CancellationToken ct = default)
    {
        if (!await EditionExistsAsync(editionId, ct)) return ServiceError.NotFound("Edition");
        var sponsors = await db.EventSponsors.AsNoTracking()
            .Where(s => s.EventId == editionId)
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .ToListAsync(ct);
        return sponsors.Select(s => s.ToAdminResponse(images)).ToList();
    }

    public async Task<ServiceResult<AdminSponsorResponse>> AddSponsorAsync(Guid editionId, SaveSponsorRequest request, CancellationToken ct = default)
    {
        if (!await EditionExistsAsync(editionId, ct)) return ServiceError.NotFound("Edition");

        var sponsor = new EventSponsor
        {
            EventId = editionId,
            SortOrder = request.SortOrder ?? await NextSortOrderAsync(db.EventSponsors.Where(s => s.EventId == editionId).Select(s => s.SortOrder), ct),
        };
        Apply(sponsor, request);
        db.EventSponsors.Add(sponsor);
        await db.SaveChangesAsync(ct);

        actionLog.Write("EventSponsorAdded", nameof(EventSponsor), sponsor.Id, new { EditionId = editionId, sponsor.Tier });
        return sponsor.ToAdminResponse(images);
    }

    public async Task<ServiceResult<AdminSponsorResponse>> UpdateSponsorAsync(Guid id, SaveSponsorRequest request, CancellationToken ct = default)
    {
        var sponsor = await db.EventSponsors.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sponsor is null) return ServiceError.NotFound("Sponsor");

        Apply(sponsor, request);
        if (request.SortOrder is { } order) sponsor.SortOrder = order;
        await db.SaveChangesAsync(ct);

        actionLog.Write("EventSponsorUpdated", nameof(EventSponsor), sponsor.Id);
        return sponsor.ToAdminResponse(images);
    }

    public async Task<bool> DeleteSponsorAsync(Guid id, CancellationToken ct = default)
    {
        var sponsor = await db.EventSponsors.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sponsor is null) return false;

        db.EventSponsors.Remove(sponsor);
        await db.SaveChangesAsync(ct);
        await images.DeleteQuietlyAsync(sponsor.Logo);
        actionLog.Write("EventSponsorDeleted", nameof(EventSponsor), id);
        return true;
    }

    public async Task<ServiceResult<AdminSponsorResponse>> SetSponsorLogoAsync(Guid id, IFormFile file, CancellationToken ct = default)
    {
        var sponsor = await db.EventSponsors.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sponsor is null) return ServiceError.NotFound("Sponsor");

        var saved = await images.ReplaceAsync(file, Folder(sponsor.EventId, "sponsors"), PublicImageService.LogoSide, sponsor.Logo,
            img => { sponsor.Logo = img; db.Touch(sponsor); }, () => db.SaveChangesAsync(ct), ct);
        if (!saved.IsSuccess) return saved.Error!;

        actionLog.Write("EventSponsorLogoChanged", nameof(EventSponsor), sponsor.Id);
        return sponsor.ToAdminResponse(images);
    }

    public async Task<ServiceResult<AdminSponsorResponse>> RemoveSponsorLogoAsync(Guid id, CancellationToken ct = default)
    {
        var sponsor = await db.EventSponsors.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sponsor is null) return ServiceError.NotFound("Sponsor");

        await RemoveImageAsync(sponsor, sponsor.Logo, () => sponsor.Logo = null, ct);
        return sponsor.ToAdminResponse(images);
    }

    private static void Apply(EventSponsor sponsor, SaveSponsorRequest request)
    {
        sponsor.Name = request.Name.Trim();
        sponsor.Tier = request.Tier.Trim();
        sponsor.WebsiteUrl = TextInput.Clean(request.WebsiteUrl);
    }

    // ---------- Helpers ----------

    /// <summary>Public image keys for an edition, e.g. ofe/{id}/people/{random}.jpg.</summary>
    internal static string Folder(Guid editionId, string kind) => $"ofe/{editionId:N}/{kind}";

    /// <summary>One more than the highest sort order in the list, so a new entry goes last.</summary>
    internal static async Task<int> NextSortOrderAsync(IQueryable<int> sortOrders, CancellationToken ct) =>
        (await sortOrders.MaxAsync(o => (int?)o, ct) ?? -1) + 1;

    private Task<bool> EditionExistsAsync(Guid editionId, CancellationToken ct) =>
        db.Events.AnyAsync(e => e.Id == editionId, ct);

    private async Task RemoveImageAsync(BaseEntity owner, StoredImage? current, Action clear, CancellationToken ct)
    {
        if (current is null) return;
        clear();
        db.Touch(owner);
        await db.SaveChangesAsync(ct);
        await images.DeleteQuietlyAsync(current);
        actionLog.Write("ImageRemoved", owner.GetType().Name, owner.Id);
    }
}
