using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Volunteers;

/// <summary>
/// A volunteer team of one edition (Media, Protocol, Ushering, Backstage support, Other), with its WhatsApp group.
/// Unique (EventId, Name); at most one Other team per edition.
/// </summary>
public class VolunteerDepartment : BaseEntity
{
    public Guid EventId { get; set; }                   // each edition has its own teams and WhatsApp groups
    public Event Event { get; set; } = null!;
    public string Name { get; set; } = "";              // citext: "Media" and "media" are the same team
    public string? WhatsappUrl { get; set; }            // required before the team can be switched on
    public bool IsOther { get; set; }                   // shows and requires "What would you like to help with?"
    public bool IsActive { get; set; }                  // off = hidden from the form; existing volunteers keep it
    public List<Volunteer> Volunteers { get; set; } = [];
}
