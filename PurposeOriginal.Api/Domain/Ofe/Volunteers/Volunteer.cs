using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Shared;

namespace PurposeOriginal.Api.Domain.Ofe.Volunteers;

/// <summary>One volunteer registration for one edition. Unique (EventId, Email).</summary>
public class Volunteer : BaseEntity
{
    public Guid EventId { get; set; }                   // lets the database enforce one registration per email per edition
    public Event Event { get; set; } = null!;
    public Guid DepartmentId { get; set; }              // must belong to the same edition (checked in code)
    public VolunteerDepartment Department { get; set; } = null!;
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public Gender Gender { get; set; }
    public string Email { get; set; } = "";             // citext, trimmed
    public string PhoneNumber { get; set; } = "";       // E.164 (form label: "WhatsApp number")
    public string CountryCode { get; set; } = "NG";     // not on the form in P1
    public string State { get; set; } = "";             // from the list for CountryCode
    public string City { get; set; } = "";
    public string? OtherDepartmentDetails { get; set; } // "What would you like to help with?"; only for the Other team
    public VolunteerStatus Status { get; set; } = VolunteerStatus.Registered;
}
