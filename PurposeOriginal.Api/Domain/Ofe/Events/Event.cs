using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;

namespace PurposeOriginal.Api.Domain.Ofe.Events;

/// <summary>
/// One OFE edition, e.g. OFE 2027. OFE is Purpose Original's only event programme, so there is no Initiative table.
/// </summary>
public class Event : BaseEntity
{
    public string Slug { get; set; } = "";          // "ofe-2027"; fixed once published (used in links and emails)
    public string Name { get; set; } = "";          // "Ogun Fashion Experience 2027"
    public EventStatus Status { get; set; } = EventStatus.Draft;   // the public API only sees Published
    public DateTime? PublishedAt { get; set; }      // first publish; from then on the slug can't change
    public DateTime StartsAt { get; set; }          // UTC, shown in Lagos time
    public DateTime EndsAt { get; set; }
    public string? Venue { get; set; }              // null = "Venue to be announced"
    public string? MapUrl { get; set; }

    // When each public form is open. Every date is optional and set whenever the team decides, in any order.
    // No open date = "Coming soon". No close date = open until admin sets one (never after the event ends).
    public DateTime? VolunteeringOpensAt { get; set; }
    public DateTime? VolunteeringClosesAt { get; set; }
    public DateTime? CastingOpensAt { get; set; }
    public DateTime? CastingClosesAt { get; set; }
    public DateTime? RegistrationOpensAt { get; set; }
    public DateTime? RegistrationClosesAt { get; set; }

    public List<VolunteerDepartment> Departments { get; set; } = [];
    public List<Casting> Castings { get; set; } = [];   // one per edition for now
    public List<TicketType> TicketTypes { get; set; } = [];
}
