using System.Globalization;
using CsvHelper;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Domain.Shared;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;
using PurposeOriginal.Api.Features.Subscribers;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Common;
using PurposeOriginal.Api.Infrastructure.Email;
using PurposeOriginal.Api.Infrastructure.Email.Templates;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>Model applications: the public 7-step submit and the admin Models screens.</summary>
public sealed class ModelApplicationService(
    AppDbContext db,
    TimeProvider time,
    FileUploadService files,
    SubscriberService subscribers,
    EmailQueue emails,
    EmailRateLimiter emailLimiter,
    IAdminActionLog actionLog)
{
    private const decimal CmPerInch = 2.54m;
    private const decimal KgPerPound = 0.45359237m;

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------- Public ----------

    /// <summary>
    /// Two phases. Phase 1 only reads: it checks the answers and the four files. Phase 2 is one save: the application,
    /// the files marked Attached, the mailing-list entry (if ticked) and the "Application received" email. If anything
    /// fails nothing is saved and the files stay Pending, so the applicant fixes the answer and resubmits without
    /// uploading again. Resubmitting exactly the same files (a lost reply) returns the original application.
    /// </summary>
    public async Task<ServiceResult<ModelApplicationSubmittedResponse>> SubmitAsync(
        string slug, SubmitModelApplicationRequest request, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking().Include(e => e.Castings)
            .FirstOrDefaultAsync(e => e.Slug == slug && e.Status == EventStatus.Published, ct);
        if (edition is null || edition.Castings.Count == 0) return ServiceError.NotFound("Edition");

        var state = FormSchedule.GetState(edition, OfeForm.Casting, Now);
        if (state != FormState.Open)
            return PublicForm.NotOpen(state, edition.CastingOpensAt, edition.CastingClosesAt);

        var email = request.AboutYou.Email.Trim();
        if (!emailLimiter.TryAcquire("model", email))
            return ServiceError.TooManyRequests("Too many attempts for this email. Please try again later.");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SubmitOnceAsync(edition, edition.Castings[0], email, request, ct);
            }
            catch (DbUpdateException ex) when (attempt == 1 && ex.IsUniqueViolation())
            {
                // The same application (or the same files) arrived twice at once: the retry sees the first one.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<ServiceResult<ModelApplicationSubmittedResponse>> SubmitOnceAsync(
        Event edition, Casting casting, string email, SubmitModelApplicationRequest r, CancellationToken ct)
    {
        var p = r.Portfolio;
        var existing = await db.ModelApplications.AsNoTracking()
            .FirstOrDefaultAsync(a => a.CastingId == casting.Id && a.Email == email, ct);
        if (existing is not null)
        {
            var sameFiles = existing.PolaroidFileId == p.PolaroidFileId && existing.HeadshotFileId == p.HeadshotFileId &&
                            existing.FullBodyFileId == p.FullBodyFileId && existing.WalkVideoFileId == p.WalkVideoFileId;
            return sameFiles
                ? new ModelApplicationSubmittedResponse(existing.Id, existing.Status)
                : ServiceError.Conflict("An application with this email has already been submitted for this edition.");
        }

        // ----- Phase 1: check everything, write nothing -----
        var errors = ValidateAnswers(r, casting, out var phone, out var measurements);
        var (verified, fileErrors) = await files.VerifyAsync(edition.Id, new Dictionary<FileKind, (Guid, string)>
        {
            [FileKind.Polaroid] = (p.PolaroidFileId, "portfolio.polaroidFileId"),
            [FileKind.Headshot] = (p.HeadshotFileId, "portfolio.headshotFileId"),
            [FileKind.FullBody] = (p.FullBodyFileId, "portfolio.fullBodyFileId"),
            [FileKind.WalkVideo] = (p.WalkVideoFileId, "portfolio.walkVideoFileId"),
        }, ct);
        foreach (var (field, messages) in fileErrors) errors[field] = messages;
        if (errors.Count > 0) return ServiceError.Validation(errors);

        // ----- Phase 2: one save -----
        var female = r.AboutYou.Gender == Gender.Female;
        var hasExperience = r.Experience.HasRunwayExperience;
        var now = Now;
        var application = new ModelApplication
        {
            CastingId = casting.Id,
            FirstName = r.AboutYou.FirstName.Trim(),
            LastName = r.AboutYou.LastName.Trim(),
            Gender = r.AboutYou.Gender,
            Age = r.AboutYou.Age,
            Email = email,
            PhoneNumber = phone,

            HeightCm = measurements.HeightCm,
            WeightKg = measurements.WeightKg,
            ChestBustCm = measurements.ChestBustCm,
            WaistCm = measurements.WaistCm,
            HipsCm = measurements.HipsCm,
            ShoulderWidthCm = measurements.ShoulderWidthCm,
            ShoeSize = r.Measurements.ShoeSize.Trim(),
            TopSize = r.Measurements.TopSize.Trim(),
            BottomSize = r.Measurements.BottomSize.Trim(),
            DressSize = female ? Clean(r.Measurements.DressSize) : null,
            SubmittedUnits = r.Measurements.Unit,

            SkinTone = r.LookAndStyle.SkinTone.Trim(),
            HairColour = r.LookAndStyle.HairColour.Trim(),
            HairLength = r.LookAndStyle.HairLength,
            WillingToCutOrStyleHair = r.LookAndStyle.WillingToCutOrStyleHair,
            OpenToCreativeDirection = r.LookAndStyle.OpenToCreativeDirection,

            HasRunwayExperience = hasExperience,
            YearsOfExperience = hasExperience ? r.Experience.YearsOfExperience : null,
            BrandsWorkedWith = hasExperience ? Clean(r.Experience.BrandsWorkedWith) : null,
            HasProfessionalTraining = r.Experience.HasProfessionalTraining,
            ComfortableInHeels = female ? r.Experience.ComfortableInHeels : null,
            ComfortableWithQuickChanges = r.Experience.ComfortableWithQuickChanges,

            PolaroidFileId = p.PolaroidFileId,
            HeadshotFileId = p.HeadshotFileId,
            FullBodyFileId = p.FullBodyFileId,
            WalkVideoFileId = p.WalkVideoFileId,
            InstagramOrPortfolioUrl = Clean(p.InstagramOrPortfolioUrl),

            MedicalConditions = r.Health.MedicalConditions.Trim(),
            Allergies = r.Health.Allergies.Trim(),
            CanStandForLongPeriods = r.Health.CanStandForLongPeriods,

            InfoAccurateConfirmedAt = now,
            RulesAgreedAt = now,
            DataStorageConsentAt = now,
        };
        db.ModelApplications.Add(application);
        foreach (var file in verified.Values) file.Status = FileStatus.Attached;
        if (r.KeepMeUpdated)
            await subscribers.OptInAsync(email, SubscriberSource.Model, edition.Id, ct);
        emails.Enqueue(email, $"{application.FirstName} {application.LastName}", EmailTemplate.ModelApplicationReceived,
            OfeEmails.ApplicationReceived(application.FirstName, edition.Name));

        await db.SaveChangesAsync(ct);
        return new ModelApplicationSubmittedResponse(application.Id, application.Status);
    }

    private sealed record Metric(decimal HeightCm, decimal WeightKg, decimal ChestBustCm, decimal WaistCm, decimal HipsCm, decimal ShoulderWidthCm);

    /// <summary>Checks the answers the attributes can't: age range, phone, plausible measurements, follow-up answers, consent.</summary>
    private static Dictionary<string, string[]> ValidateAnswers(
        SubmitModelApplicationRequest r, Casting casting, out string phone, out Metric metric)
    {
        var errors = new Dictionary<string, string[]>();

        var age = r.AboutYou.Age;
        if ((casting.MinAge is { } min && age < min) || (casting.MaxAge is { } max && age > max))
            errors["aboutYou.age"] = [(casting.MinAge, casting.MaxAge) switch
            {
                ({ } lo, { } hi) => $"This casting is for ages {lo} to {hi}.",
                ({ } lo, null) => $"This casting is for ages {lo} and over.",
                (null, { } hi) => $"This casting is for ages {hi} and under.",
                _ => "",
            }];

        if (!PhoneNumber.TryNormalize(r.AboutYou.PhoneNumber, out phone))
            errors["aboutYou.phoneNumber"] = ["Enter a valid WhatsApp number, e.g. 0803 123 4567."];

        var m = r.Measurements;
        var imperial = m.Unit == "imperial";
        decimal Length(decimal v) => Math.Round(imperial ? v * CmPerInch : v, 1);
        metric = new Metric(Length(m.Height), Math.Round(imperial ? m.Weight * KgPerPound : m.Weight, 1),
            Length(m.ChestBust), Length(m.Waist), Length(m.Hips), Length(m.ShoulderWidth));

        void Check(string field, decimal value, decimal low, decimal high, string unit)
        {
            if (value < low || value > high)
                errors[$"measurements.{field}"] = [$"That doesn't look right. Check the {unit} and the unit (metric or imperial)."];
        }
        Check("height", metric.HeightCm, 80, 230, "height");
        Check("weight", metric.WeightKg, 15, 250, "weight");
        Check("chestBust", metric.ChestBustCm, 40, 200, "chest/bust");
        Check("waist", metric.WaistCm, 30, 200, "waist");
        Check("hips", metric.HipsCm, 40, 200, "hips");
        Check("shoulderWidth", metric.ShoulderWidthCm, 20, 80, "shoulder width");

        if (r.Experience.HasRunwayExperience)
        {
            if (r.Experience.YearsOfExperience is null)
                errors["experience.yearsOfExperience"] = ["How many years of runway experience do you have?"];
            if (string.IsNullOrWhiteSpace(r.Experience.BrandsWorkedWith))
                errors["experience.brandsWorkedWith"] = ["Which brands or shows have you walked for?"];
        }

        if (!r.Consent.InfoAccurate) errors["consent.infoAccurate"] = ["Please confirm your information is accurate."];
        if (!r.Consent.AgreeToRules) errors["consent.agreeToRules"] = ["Please agree to the casting rules."];
        if (!r.Consent.ConsentToDataStorage) errors["consent.consentToDataStorage"] = ["Please agree to us storing your application."];

        return errors;
    }

    // ---------- Admin ----------

    public async Task<ServiceResult<PagedResponse<ModelApplicationListItemResponse>>> ListAsync(ModelApplicationListQuery query, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == query.EditionId, ct))
            return ServiceError.NotFound("Edition");

        var filtered = Filter(query);
        var total = await filtered.CountAsync(ct);
        var items = await filtered
            .OrderByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(a => new ModelApplicationListItemResponse(
                a.Id, a.FirstName, a.LastName, a.Gender, a.Age, a.Email, a.PhoneNumber,
                a.HeightCm, a.HasRunwayExperience, a.Status, a.CreatedAt))
            .ToListAsync(ct);
        return new PagedResponse<ModelApplicationListItemResponse>(items, query.Page, query.PageSize, total);
    }

    /// <summary>The full application with fresh file links. Health answers only when <paramref name="canSeeHealth"/>.</summary>
    public async Task<ServiceResult<ModelApplicationResponse>> GetAsync(Guid id, bool canSeeHealth, CancellationToken ct = default)
    {
        var a = await db.ModelApplications.AsNoTracking()
            .Include(x => x.Casting)
            .Include(x => x.PolaroidFile).Include(x => x.HeadshotFile).Include(x => x.FullBodyFile).Include(x => x.WalkVideoFile)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ServiceError.NotFound("Application");

        string? changedBy = null;
        if (a.StatusChangedByUserId is { } userId)
            changedBy = await db.Users.Where(u => u.Id == userId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct);

        var polaroid = files.GetViewLink(a.PolaroidFile, out var expiresAt);
        return new ModelApplicationResponse(
            a.Id, a.Casting.EventId, a.CastingId,
            a.FirstName, a.LastName, a.Gender, a.Age, a.Email, a.PhoneNumber,
            new MeasurementsResponse(a.HeightCm, a.WeightKg, a.ChestBustCm, a.WaistCm, a.HipsCm, a.ShoulderWidthCm,
                a.ShoeSize, a.TopSize, a.BottomSize, a.DressSize, a.SubmittedUnits),
            new LookAndStyleResponse(a.SkinTone, a.HairColour, a.HairLength, a.WillingToCutOrStyleHair, a.OpenToCreativeDirection),
            new ExperienceResponse(a.HasRunwayExperience, a.YearsOfExperience, a.BrandsWorkedWith, a.HasProfessionalTraining,
                a.ComfortableInHeels, a.ComfortableWithQuickChanges),
            new PortfolioResponse(polaroid, files.GetViewLink(a.HeadshotFile, out _), files.GetViewLink(a.FullBodyFile, out _),
                files.GetViewLink(a.WalkVideoFile, out _), a.InstagramOrPortfolioUrl, expiresAt),
            canSeeHealth ? new HealthResponse(a.MedicalConditions, a.Allergies, a.CanStandForLongPeriods) : null,
            new ConsentResponse(a.InfoAccurateConfirmedAt, a.RulesAgreedAt, a.DataStorageConsentAt),
            a.Status, a.StatusChangedByUserId, changedBy, a.StatusChangedAt, a.CreatedAt);
    }

    /// <summary>Records who changed the status and when. Moving to Selected emails the model the selected-models WhatsApp link.</summary>
    public async Task<ServiceResult<ModelApplicationResponse>> UpdateStatusAsync(
        Guid id, UpdateModelApplicationStatusRequest request, Guid changedByUserId, bool canSeeHealth, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Status))
            return ServiceError.Validation("status", "Choose a valid status.");

        var a = await db.ModelApplications.Include(x => x.Casting).ThenInclude(c => c.Event).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null) return ServiceError.NotFound("Application");

        var from = a.Status;
        if (from != request.Status)
        {
            if (request.Status == ModelApplicationStatus.Selected)
            {
                if (a.Casting.SelectedWhatsappUrl is null)
                    return ServiceError.Validation("status", "Add the selected models' WhatsApp link in the casting settings first: it goes in the email.");
                emails.Enqueue(a.Email, $"{a.FirstName} {a.LastName}", EmailTemplate.ModelSelected,
                    OfeEmails.ModelSelected(a.FirstName, a.Casting.Event.Name, a.Casting.SelectedWhatsappUrl));
            }

            a.Status = request.Status;
            a.StatusChangedByUserId = changedByUserId;
            a.StatusChangedAt = Now;
            await db.SaveChangesAsync(ct);   // status and email together
            actionLog.Write("ModelApplicationStatusChanged", nameof(ModelApplication), a.Id, new { From = from, To = a.Status });
        }

        return await GetAsync(id, canSeeHealth, ct);
    }

    /// <summary>The filtered list as CSV, without health answers. Logged with its row count.</summary>
    public async Task<ServiceResult<CsvFile>> ExportCsvAsync(ModelApplicationFilter filter, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == filter.EditionId, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var rows = await Filter(filter).OrderBy(a => a.LastName).ThenBy(a => a.FirstName).ToListAsync(ct);

        var stream = new MemoryStream();
        var options = new CsvWriterOptions { Injection = CsvInjection.Escape, WriteByteOrderMark = true, FormatProvider = CultureInfo.InvariantCulture };
        await using (var csv = CsvWriter.Create(stream, options, leaveOpen: true))
        {
            csv.WriteHeader("First name", "Last name", "Gender", "Age", "Email", "WhatsApp number",
                "Height (cm)", "Weight (kg)", "Chest/bust (cm)", "Waist (cm)", "Hips (cm)", "Shoulders (cm)",
                "Shoe size", "Top size", "Bottom size", "Dress size", "Skin tone", "Hair colour", "Hair length",
                "Will cut or style hair", "Open to creative direction", "Runway experience", "Years", "Brands",
                "Professional training", "Comfortable in heels", "Quick changes", "Instagram or portfolio",
                "Status", "Submitted (Lagos time)");
            foreach (var a in rows)
            {
                csv.WriteRecord(a.FirstName, a.LastName, a.Gender.ToString(), Num(a.Age), a.Email, a.PhoneNumber,
                    Num(a.HeightCm), Num(a.WeightKg), Num(a.ChestBustCm), Num(a.WaistCm), Num(a.HipsCm), Num(a.ShoulderWidthCm),
                    a.ShoeSize, a.TopSize, a.BottomSize, a.DressSize, a.SkinTone, a.HairColour, a.HairLength.ToString(),
                    YesNo(a.WillingToCutOrStyleHair), YesNo(a.OpenToCreativeDirection), YesNo(a.HasRunwayExperience),
                    a.YearsOfExperience is { } y ? Num(y) : null, a.BrandsWorkedWith,
                    YesNo(a.HasProfessionalTraining), a.ComfortableInHeels?.ToString(), YesNo(a.ComfortableWithQuickChanges),
                    a.InstagramOrPortfolioUrl, a.Status.ToString(),
                    LagosTime.ToLagos(a.CreatedAt).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            }
        }

        actionLog.Write("ModelApplicationsExported", nameof(Event), edition.Id, new
        {
            Count = rows.Count, filter.Status, filter.Gender, filter.MinAge, filter.MaxAge,
            Searched = !string.IsNullOrWhiteSpace(filter.Search),
        });
        return new CsvFile(stream.ToArray(), $"model-applications-{edition.Slug}-{LagosTime.ToLagos(Now):yyyyMMdd-HHmm}.csv", rows.Count);
    }

    // ---------- Helpers ----------

    private IQueryable<ModelApplication> Filter(ModelApplicationFilter f)
    {
        var q = db.ModelApplications.AsNoTracking().Where(a => a.Casting.EventId == f.EditionId);
        if (f.Status is { } status) q = q.Where(a => a.Status == status);
        if (f.Gender is { } gender) q = q.Where(a => a.Gender == gender);
        if (f.MinAge is { } minAge) q = q.Where(a => a.Age >= minAge);
        if (f.MaxAge is { } maxAge) q = q.Where(a => a.Age <= maxAge);
        if (f.MinHeightCm is { } minHeight) q = q.Where(a => a.HeightCm >= minHeight);
        if (f.MaxHeightCm is { } maxHeight) q = q.Where(a => a.HeightCm <= maxHeight);
        if (f.HasRunwayExperience is { } experienced) q = q.Where(a => a.HasRunwayExperience == experienced);

        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var term = f.Search.Trim();
            var pattern = $"%{term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
            var phone = PhoneNumber.TryNormalize(term, out var normalized) ? normalized : null;
            q = q.Where(a =>
                EF.Functions.ILike(a.FirstName, pattern, @"\") ||
                EF.Functions.ILike(a.LastName, pattern, @"\") ||
                EF.Functions.ILike(a.FirstName + " " + a.LastName, pattern, @"\") ||
                EF.Functions.ILike(a.Email, pattern, @"\") ||
                EF.Functions.ILike(a.PhoneNumber, pattern, @"\") ||
                (phone != null && a.PhoneNumber == phone));
        }
        return q;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string Num(decimal value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);
    private static string YesNo(bool value) => value ? "Yes" : "No";
}
