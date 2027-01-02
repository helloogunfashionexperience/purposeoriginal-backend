using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Content.Dtos;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;

namespace PurposeOriginal.Api.Features.Ofe.Events.Dtos;

// ---------- Public ----------

/// <summary>A published edition as the public site sees it.</summary>
public sealed record EventResponse(
    string Slug,
    string Name,
    DateTime StartsAt,
    DateTime EndsAt,
    string? Venue,                 // null = "Venue to be announced"
    string? MapUrl,
    string? Theme,
    string? Description,           // plain text; blank lines separate paragraphs
    string? Highlights,            // "how it went", once the edition is over
    string? VideoUrl,              // YouTube or Vimeo link
    ImageResponse? Cover,
    FormStatusResponse Volunteering,
    FormStatusResponse Casting,
    FormStatusResponse Registration,                       // SoldOut when every active ticket type is gone
    IReadOnlyList<TicketTypeResponse> TicketTypes,          // active only, cheapest first
    IReadOnlyList<PublicDepartmentResponse> Departments,   // active teams only, Other last; no WhatsApp links
    PublicCastingResponse? ModelCall,                      // the age range shown on the model form
    IReadOnlyList<ProgrammeItemResponse> Programme,        // by start time
    IReadOnlyList<PublicPersonResponse> People,            // in the order staff set
    IReadOnlyList<PublicSponsorResponse> Sponsors);        // in the order staff set

/// <summary>A past edition in the archive (OFE-04).</summary>
public sealed record ArchivedEditionResponse(
    string Slug, string Name, string? Theme, DateTime StartsAt, DateTime EndsAt, string? Venue, ImageResponse? Cover,
    int AlbumCount);   // published gallery albums with photos

public sealed record PublicDepartmentResponse(Guid Id, string Name, bool IsOther);

/// <summary>Null ages = no limit.</summary>
public sealed record PublicCastingResponse(int? MinAge, int? MaxAge);

public sealed record FormStatusResponse(FormState State, DateTime? OpensAt, DateTime? ClosesAt);

// ---------- Admin ----------

public sealed record EditionListItemResponse(
    Guid Id, string Slug, string Name, EventStatus Status, DateTime StartsAt, DateTime EndsAt);

public sealed record EditionResponse(
    Guid Id,
    string Slug,
    string Name,
    EventStatus Status,
    bool SlugLocked,               // true once the edition has been published
    DateTime StartsAt,
    DateTime EndsAt,
    string? Venue,
    string? MapUrl,
    FormDatesResponse FormDates,
    FormStatusResponse Volunteering,   // preview of what the public button says right now
    FormStatusResponse Casting,
    FormStatusResponse Registration,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record FormDatesResponse(
    DateTime? VolunteeringOpensAt, DateTime? VolunteeringClosesAt,
    DateTime? CastingOpensAt, DateTime? CastingClosesAt,
    DateTime? RegistrationOpensAt, DateTime? RegistrationClosesAt);

public sealed record CreateEditionRequest
{
    [StringLength(100, MinimumLength = 3)]
    [RegularExpression(EditionRules.SlugPattern, ErrorMessage = EditionRules.SlugMessage)]
    public required string Slug { get; init; }

    [Required, StringLength(200, MinimumLength = 3)]
    public required string Name { get; init; }

    public required DateTimeOffset StartsAt { get; init; }
    public required DateTimeOffset EndsAt { get; init; }

    [StringLength(300)]
    public string? Venue { get; init; }

    [Url, StringLength(2000)]
    public string? MapUrl { get; init; }
}

/// <summary>The slug can't change once the edition has been published.</summary>
public sealed record UpdateEditionRequest
{
    [StringLength(100, MinimumLength = 3)]
    [RegularExpression(EditionRules.SlugPattern, ErrorMessage = EditionRules.SlugMessage)]
    public required string Slug { get; init; }

    [Required, StringLength(200, MinimumLength = 3)]
    public required string Name { get; init; }

    public required DateTimeOffset StartsAt { get; init; }
    public required DateTimeOffset EndsAt { get; init; }

    [StringLength(300)]
    public string? Venue { get; init; }

    [Url, StringLength(2000)]
    public string? MapUrl { get; init; }
}

/// <summary>
/// Each form's dates, set independently and in any order. Leave a date null to clear it.
/// A close date needs an open date; close must come after open. To close a form early, set its close date to now.
/// </summary>
public sealed record UpdateFormDatesRequest
{
    public DateTimeOffset? VolunteeringOpensAt { get; init; }
    public DateTimeOffset? VolunteeringClosesAt { get; init; }
    public DateTimeOffset? CastingOpensAt { get; init; }
    public DateTimeOffset? CastingClosesAt { get; init; }
    public DateTimeOffset? RegistrationOpensAt { get; init; }
    public DateTimeOffset? RegistrationClosesAt { get; init; }
}

// ---------- Mapping (explicit, no AutoMapper) ----------

public static class EventMappings
{
    public static FormStatusResponse ToFormStatus(this Event e, OfeForm form, DateTime now, bool soldOut = false)
    {
        var (opens, closes) = FormSchedule.GetWindow(e, form);
        return new FormStatusResponse(FormSchedule.GetState(opens, closes, e.EndsAt, now, soldOut), opens, closes);
    }

    /// <summary>
    /// Needs <see cref="Event.Departments"/>, <see cref="Event.Castings"/>, <see cref="Event.TicketTypes"/>,
    /// <see cref="Event.ProgrammeItems"/>, <see cref="Event.People"/> and <see cref="Event.Sponsors"/> loaded;
    /// inactive teams and ticket types are left out.
    /// </summary>
    public static EventResponse ToResponse(this Event e, DateTime now, PublicImageService images)
    {
        var ticketTypes = e.TicketTypes.Where(t => t.IsActive)
            .OrderBy(t => t.PriceKobo).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var soldOut = ticketTypes.Count > 0 && ticketTypes.All(t => t.IsSoldOut);
        return new EventResponse(
        e.Slug, e.Name, e.StartsAt, e.EndsAt, e.Venue, e.MapUrl,
        e.Theme, e.Description, e.Highlights, e.VideoUrl, images.ToResponse(e.Cover),
        e.ToFormStatus(OfeForm.Volunteering, now),
        e.ToFormStatus(OfeForm.Casting, now),
        e.ToFormStatus(OfeForm.Registration, now, soldOut),
        ticketTypes.Select(t => new TicketTypeResponse(t.Id, t.Name, t.Description, t.PriceKobo, t.MaxPerOrder, t.IsSoldOut)).ToList(),
        e.Departments
            .Where(d => d.IsActive)
            .OrderBy(d => d.IsOther).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .Select(d => new PublicDepartmentResponse(d.Id, d.Name, d.IsOther))
            .ToList(),
        e.Castings.Select(c => new PublicCastingResponse(c.MinAge, c.MaxAge)).FirstOrDefault(),
        e.ProgrammeItems.OrderBy(p => p.StartsAt).ThenBy(p => p.Title, StringComparer.OrdinalIgnoreCase)
            .Select(p => p.ToResponse()).ToList(),
        e.People.OrderBy(p => p.SortOrder).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(p => new PublicPersonResponse(p.Id, p.Name, p.Role, p.Title, p.Bio, p.LinkUrl, images.ToResponse(p.Photo)))
            .ToList(),
        e.Sponsors.OrderBy(s => s.SortOrder).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s => new PublicSponsorResponse(s.Id, s.Name, s.Tier, s.WebsiteUrl, images.ToResponse(s.Logo)))
            .ToList());
    }

    public static EditionListItemResponse ToListItem(this Event e) =>
        new(e.Id, e.Slug, e.Name, e.Status, e.StartsAt, e.EndsAt);

    public static EditionResponse ToEditionResponse(this Event e, DateTime now) => new(
        e.Id, e.Slug, e.Name, e.Status, e.PublishedAt is not null,
        e.StartsAt, e.EndsAt, e.Venue, e.MapUrl,
        new FormDatesResponse(
            e.VolunteeringOpensAt, e.VolunteeringClosesAt,
            e.CastingOpensAt, e.CastingClosesAt,
            e.RegistrationOpensAt, e.RegistrationClosesAt),
        e.ToFormStatus(OfeForm.Volunteering, now),
        e.ToFormStatus(OfeForm.Casting, now),
        e.ToFormStatus(OfeForm.Registration, now),
        e.CreatedAt, e.UpdatedAt);
}

public static class EditionRules
{
    public const string SlugPattern = "^[a-z0-9]+(-[a-z0-9]+)*$";
    public const string SlugMessage = "Use lowercase letters, numbers and single hyphens, e.g. ofe-2027.";

    /// <summary>Slugs that would clash with public routes such as GET /api/ofe/current.</summary>
    public static readonly HashSet<string> ReservedSlugs = ["current", "editions", "announcements", "gallery"];
}
