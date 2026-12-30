using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Domain.Shared;

namespace PurposeOriginal.Api.Features.Ofe.Models.Dtos;

// ---------- Public: the 7-step form, one section per step ----------

public sealed record SubmitModelApplicationRequest
{
    public required AboutYouSection AboutYou { get; init; }
    public required MeasurementsSection Measurements { get; init; }
    public required LookAndStyleSection LookAndStyle { get; init; }
    public required ExperienceSection Experience { get; init; }
    public required PortfolioSection Portfolio { get; init; }
    public required HealthSection Health { get; init; }
    public required ConsentSection Consent { get; init; }
    /// <summary>The unticked "Keep me updated about OFE" box on step 7.</summary>
    public bool KeepMeUpdated { get; init; }
    public string? TurnstileToken { get; init; }
}

public sealed record AboutYouSection
{
    [Required, StringLength(100)] public required string FirstName { get; init; }
    [Required, StringLength(100)] public required string LastName { get; init; }
    public required Gender Gender { get; init; }
    [Range(1, 100)] public required int Age { get; init; }
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    /// <summary>WhatsApp number, any common format; stored as +234...</summary>
    [Required, StringLength(30)] public required string PhoneNumber { get; init; }
}

/// <summary>
/// Lengths in cm (metric) or inches (imperial); weight in kg or lb. Stored metric.
/// Sizes are free text including the system, e.g. "EU 39", "UK 8".
/// </summary>
public sealed record MeasurementsSection
{
    [Required, RegularExpression("^(metric|imperial)$", ErrorMessage = "Use metric or imperial.")]
    public required string Unit { get; init; }
    [Range(1, 300)] public required decimal Height { get; init; }
    [Range(1, 600)] public required decimal Weight { get; init; }
    [Range(1, 300)] public required decimal ChestBust { get; init; }
    [Range(1, 300)] public required decimal Waist { get; init; }
    [Range(1, 300)] public required decimal Hips { get; init; }
    [Range(1, 300)] public required decimal ShoulderWidth { get; init; }
    [Required, StringLength(30)] public required string ShoeSize { get; init; }
    [Required, StringLength(30)] public required string TopSize { get; init; }
    [Required, StringLength(30)] public required string BottomSize { get; init; }
    /// <summary>Female applicants only; ignored otherwise.</summary>
    [StringLength(30)] public string? DressSize { get; init; }
}

public sealed record LookAndStyleSection
{
    [Required, StringLength(50)] public required string SkinTone { get; init; }
    [Required, StringLength(50)] public required string HairColour { get; init; }
    public required HairLength HairLength { get; init; }
    public required bool WillingToCutOrStyleHair { get; init; }
    public required bool OpenToCreativeDirection { get; init; }
}

public sealed record ExperienceSection
{
    public required bool HasRunwayExperience { get; init; }
    /// <summary>Required with runway experience; ignored without.</summary>
    [Range(0, 60)] public int? YearsOfExperience { get; init; }
    /// <summary>Required with runway experience; ignored without.</summary>
    [StringLength(1000)] public string? BrandsWorkedWith { get; init; }
    public required bool HasProfessionalTraining { get; init; }
    /// <summary>Female applicants only, optional; ignored otherwise.</summary>
    public YesNoMaybe? ComfortableInHeels { get; init; }
    public required bool ComfortableWithQuickChanges { get; init; }
}

/// <summary>The ids returned by POST /api/ofe/{slug}/files, one of each kind.</summary>
public sealed record PortfolioSection
{
    public required Guid PolaroidFileId { get; init; }
    public required Guid HeadshotFileId { get; init; }
    public required Guid FullBodyFileId { get; init; }
    public required Guid WalkVideoFileId { get; init; }
    [Url, StringLength(500)] public string? InstagramOrPortfolioUrl { get; init; }
}

public sealed record HealthSection
{
    /// <summary>"None" is a valid answer.</summary>
    [Required, StringLength(1000)] public required string MedicalConditions { get; init; }
    [Required, StringLength(1000)] public required string Allergies { get; init; }
    public required bool CanStandForLongPeriods { get; init; }
}

/// <summary>All three must be true.</summary>
public sealed record ConsentSection
{
    public bool InfoAccurate { get; init; }
    public bool AgreeToRules { get; init; }
    public bool ConsentToDataStorage { get; init; }
}

public sealed record ModelApplicationSubmittedResponse(Guid ApplicationId, ModelApplicationStatus Status);

// ---------- Admin: casting settings ----------

public sealed record CastingResponse(
    Guid Id, Guid EditionId, string Title, int? MinAge, int? MaxAge, string? SelectedWhatsappUrl, int ApplicationCount);

public sealed record UpdateCastingRequest
{
    [Required, StringLength(200, MinimumLength = 3)] public required string Title { get; init; }
    [Range(1, 100)] public int? MinAge { get; init; }
    [Range(1, 100)] public int? MaxAge { get; init; }
    /// <summary>Sent to every model marked Selected. Required before anyone can be selected.</summary>
    [StringLength(500)] public string? SelectedWhatsappUrl { get; init; }
}

// ---------- Admin: applications ----------

public record ModelApplicationFilter
{
    [BindRequired] public Guid EditionId { get; init; }
    public ModelApplicationStatus? Status { get; init; }
    public Gender? Gender { get; init; }
    [Range(1, 100)] public int? MinAge { get; init; }
    [Range(1, 100)] public int? MaxAge { get; init; }
    [Range(1, 300)] public decimal? MinHeightCm { get; init; }
    [Range(1, 300)] public decimal? MaxHeightCm { get; init; }
    public bool? HasRunwayExperience { get; init; }
    /// <summary>Matches name, email or WhatsApp number (any format).</summary>
    [StringLength(200)] public string? Search { get; init; }
}

public sealed record ModelApplicationListQuery : ModelApplicationFilter
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

/// <summary>No health answers in lists or exports.</summary>
public sealed record ModelApplicationListItemResponse(
    Guid Id, string FirstName, string LastName, Gender Gender, int Age, string Email, string PhoneNumber,
    decimal HeightCm, bool HasRunwayExperience, ModelApplicationStatus Status, DateTime CreatedAt);

public sealed record FileLinkResponse(Guid FileId, string ContentType, long SizeBytes, string Url);

/// <summary>
/// One application. File links are made fresh for each request and stop working at <c>LinksExpireAt</c>.
/// <c>Health</c> is null for staff without access to health answers.
/// </summary>
public sealed record ModelApplicationResponse(
    Guid Id, Guid EditionId, Guid CastingId,
    string FirstName, string LastName, Gender Gender, int Age, string Email, string PhoneNumber,
    MeasurementsResponse Measurements,
    LookAndStyleResponse LookAndStyle,
    ExperienceResponse Experience,
    PortfolioResponse Portfolio,
    HealthResponse? Health,
    ConsentResponse Consent,
    ModelApplicationStatus Status,
    Guid? StatusChangedByUserId, string? StatusChangedByName, DateTime? StatusChangedAt,
    DateTime CreatedAt);

public sealed record MeasurementsResponse(
    decimal HeightCm, decimal WeightKg, decimal ChestBustCm, decimal WaistCm, decimal HipsCm, decimal ShoulderWidthCm,
    string ShoeSize, string TopSize, string BottomSize, string? DressSize, string SubmittedUnits);

public sealed record LookAndStyleResponse(
    string SkinTone, string HairColour, HairLength HairLength, bool WillingToCutOrStyleHair, bool OpenToCreativeDirection);

public sealed record ExperienceResponse(
    bool HasRunwayExperience, int? YearsOfExperience, string? BrandsWorkedWith, bool HasProfessionalTraining,
    YesNoMaybe? ComfortableInHeels, bool ComfortableWithQuickChanges);

public sealed record PortfolioResponse(
    FileLinkResponse Polaroid, FileLinkResponse Headshot, FileLinkResponse FullBody, FileLinkResponse WalkVideo,
    string? InstagramOrPortfolioUrl, DateTime LinksExpireAt);

public sealed record HealthResponse(string MedicalConditions, string Allergies, bool CanStandForLongPeriods);

public sealed record ConsentResponse(DateTime InfoAccurateConfirmedAt, DateTime RulesAgreedAt, DateTime DataStorageConsentAt);

public sealed record UpdateModelApplicationStatusRequest
{
    public required ModelApplicationStatus Status { get; init; }
}
