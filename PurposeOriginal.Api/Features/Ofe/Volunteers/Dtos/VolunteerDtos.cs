using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Domain.Shared;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers.Dtos;

// ---------- Public ----------

public sealed record RegisterVolunteerRequest
{
    [Required, StringLength(100)] public required string FirstName { get; init; }
    [Required, StringLength(100)] public required string LastName { get; init; }
    public required Gender Gender { get; init; }
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    /// <summary>WhatsApp number; "0803 123 4567" and "+234 803 123 4567" both work. Stored as +2348031234567.</summary>
    [Required, StringLength(30)] public required string PhoneNumber { get; init; }
    /// <summary>Not on the form in P1; only NG is supported.</summary>
    [StringLength(2)] public string CountryCode { get; init; } = "NG";
    /// <summary>One of GET /api/locations/states?country=NG.</summary>
    [Required, StringLength(100)] public required string State { get; init; }
    [Required, StringLength(100)] public required string City { get; init; }
    public required Guid DepartmentId { get; init; }
    /// <summary>"What would you like to help with?" Required only for the Other team.</summary>
    [StringLength(1000)] public string? OtherDepartmentDetails { get; init; }
    /// <summary>The unticked "Keep me updated about OFE" box. Only a tick adds the person to the mailing list.</summary>
    public bool KeepMeUpdated { get; init; }
    public string? TurnstileToken { get; init; }
}

/// <summary>
/// <see cref="WhatsappUrl"/> is the team's group link, shown on screen (there is no volunteer email in the MVP).
/// <see cref="AlreadyRegistered"/> is true when this email had already signed up for this edition: the response then
/// shows the team they first chose, which is also how a volunteer recovers a lost link.
/// </summary>
public sealed record VolunteerRegisteredResponse(string DepartmentName, string? WhatsappUrl, bool AlreadyRegistered);

// ---------- Admin: volunteers ----------

/// <summary>Filters for the volunteer list and the CSV export.</summary>
public record VolunteerFilter
{
    [BindRequired] public Guid EditionId { get; init; }
    public Guid? DepartmentId { get; init; }
    public VolunteerStatus? Status { get; init; }
    public Gender? Gender { get; init; }
    [StringLength(100)] public string? State { get; init; }
    /// <summary>Matches first name, last name, full name, email, WhatsApp number or city.</summary>
    [StringLength(200)] public string? Search { get; init; }
}

public sealed record VolunteerListQuery : VolunteerFilter
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed record VolunteerListItemResponse(
    Guid Id, string FirstName, string LastName, Gender Gender, string Email, string PhoneNumber,
    Guid DepartmentId, string DepartmentName, string State, string City, VolunteerStatus Status, DateTime CreatedAt);

public sealed record VolunteerResponse(
    Guid Id, Guid EditionId, string FirstName, string LastName, Gender Gender, string Email, string PhoneNumber,
    Guid DepartmentId, string DepartmentName, string? OtherDepartmentDetails,
    string CountryCode, string State, string City, VolunteerStatus Status, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record UpdateVolunteerStatusRequest
{
    public required VolunteerStatus Status { get; init; }
}

// ---------- Admin: teams (departments) ----------

public sealed record DepartmentResponse(
    Guid Id, Guid EditionId, string Name, string? WhatsappUrl, bool IsOther, bool IsActive, int VolunteerCount);

public sealed record CreateDepartmentRequest
{
    public required Guid EditionId { get; init; }
    [Required, StringLength(100, MinimumLength = 2)] public required string Name { get; init; }
    /// <summary>The team's WhatsApp group link (https://chat.whatsapp.com/...). Required to switch the team on.</summary>
    [StringLength(500)] public string? WhatsappUrl { get; init; }
    /// <summary>The "Other" team asks volunteers what they'd like to help with. One per edition.</summary>
    public bool IsOther { get; init; }
    public bool IsActive { get; init; }
}

/// <summary>Whether a team is the Other team can't change after it's created.</summary>
public sealed record UpdateDepartmentRequest
{
    [Required, StringLength(100, MinimumLength = 2)] public required string Name { get; init; }
    [StringLength(500)] public string? WhatsappUrl { get; init; }
    public required bool IsActive { get; init; }
}

// ---------- Mapping ----------

public static class VolunteerMappings
{
    public static VolunteerResponse ToResponse(this Volunteer v) => new(
        v.Id, v.EventId, v.FirstName, v.LastName, v.Gender, v.Email, v.PhoneNumber,
        v.DepartmentId, v.Department.Name, v.OtherDepartmentDetails,
        v.CountryCode, v.State, v.City, v.Status, v.CreatedAt, v.UpdatedAt);

    public static DepartmentResponse ToResponse(this VolunteerDepartment d, int volunteerCount) =>
        new(d.Id, d.EventId, d.Name, d.WhatsappUrl, d.IsOther, d.IsActive, volunteerCount);
}
