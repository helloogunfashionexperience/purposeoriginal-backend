using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Domain.Shared;

namespace PurposeOriginal.Api.Domain.Ofe.Models;

/// <summary>
/// One model's application: the 7 steps of the form. Unique (CastingId, Email). Each file id is unique, so a file can
/// never belong to two applications. Measurements are stored metric whatever unit was submitted.
/// </summary>
public class ModelApplication : BaseEntity
{
    public Guid CastingId { get; set; }
    public Casting Casting { get; set; } = null!;

    // Step 1: About you
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public Gender Gender { get; set; }
    public int Age { get; set; }
    public string Email { get; set; } = "";             // citext, trimmed
    public string PhoneNumber { get; set; } = "";       // E.164 (form label: "WhatsApp number")

    // Step 2: Measurements (cm / kg)
    public decimal HeightCm { get; set; }
    public decimal WeightKg { get; set; }
    public decimal ChestBustCm { get; set; }
    public decimal WaistCm { get; set; }
    public decimal HipsCm { get; set; }
    public decimal ShoulderWidthCm { get; set; }
    public string ShoeSize { get; set; } = "";          // free text including the system, e.g. "EU 39"
    public string TopSize { get; set; } = "";
    public string BottomSize { get; set; } = "";
    public string? DressSize { get; set; }              // female only, optional
    public string SubmittedUnits { get; set; } = "metric";   // what the applicant typed in: metric or imperial

    // Step 3: Look and style
    public string SkinTone { get; set; } = "";
    public string HairColour { get; set; } = "";
    public HairLength HairLength { get; set; }
    public bool WillingToCutOrStyleHair { get; set; }
    public bool OpenToCreativeDirection { get; set; }

    // Step 4: Experience
    public bool HasRunwayExperience { get; set; }
    public int? YearsOfExperience { get; set; }         // only with runway experience
    public string? BrandsWorkedWith { get; set; }       // only with runway experience
    public bool HasProfessionalTraining { get; set; }
    public YesNoMaybe? ComfortableInHeels { get; set; } // female only, optional
    public bool ComfortableWithQuickChanges { get; set; }

    // Step 5: Portfolio
    public Guid PolaroidFileId { get; set; }
    public StoredFile PolaroidFile { get; set; } = null!;
    public Guid HeadshotFileId { get; set; }
    public StoredFile HeadshotFile { get; set; } = null!;
    public Guid FullBodyFileId { get; set; }
    public StoredFile FullBodyFile { get; set; } = null!;
    public Guid WalkVideoFileId { get; set; }
    public StoredFile WalkVideoFile { get; set; } = null!;
    public string? InstagramOrPortfolioUrl { get; set; }

    // Step 6: Health (only for staff with the CanSeeHealthData policy, MOD-05; never logged)
    public string MedicalConditions { get; set; } = "";  // "None" is a valid answer
    public string Allergies { get; set; } = "";
    public bool CanStandForLongPeriods { get; set; }

    // Step 7: Consent (when each was given)
    public DateTime InfoAccurateConfirmedAt { get; set; }
    public DateTime RulesAgreedAt { get; set; }
    public DateTime DataStorageConsentAt { get; set; }

    public ModelApplicationStatus Status { get; set; } = ModelApplicationStatus.Submitted;
    public Guid? StatusChangedByUserId { get; set; }     // "Selected by Ada, 3 Feb"
    public DateTime? StatusChangedAt { get; set; }
}
