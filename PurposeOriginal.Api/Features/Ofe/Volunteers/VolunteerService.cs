using System.Globalization;
using CsvHelper;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Volunteers.Dtos;
using PurposeOriginal.Api.Features.Subscribers;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Common;
using PurposeOriginal.Api.Infrastructure.Reference;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers;

/// <summary>A registration result: the response, and whether a new volunteer was created (201) or found (200).</summary>
public sealed record VolunteerRegistration(VolunteerRegisteredResponse Response, bool Created);

/// <summary>A generated file for download.</summary>
public sealed record CsvFile(byte[] Content, string FileName, int RowCount);

/// <summary>Volunteer sign-up (public) and the Volunteers screens (admin).</summary>
public sealed class VolunteerService(
    AppDbContext db,
    TimeProvider time,
    SubscriberService subscribers,
    EmailRateLimiter emailLimiter,
    IAdminActionLog actionLog)
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------- Public ----------

    /// <summary>
    /// One registration per email per edition. The same email again gets its existing team and link back
    /// (<c>alreadyRegistered: true</c>), which is also how a volunteer recovers a lost link. No email is sent.
    /// </summary>
    public async Task<ServiceResult<VolunteerRegistration>> RegisterAsync(string slug, RegisterVolunteerRequest request, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Slug == slug && e.Status == EventStatus.Published, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var state = FormSchedule.GetState(edition, OfeForm.Volunteering, Now);
        if (state != FormState.Open)
            return PublicForm.NotOpen(state, edition.VolunteeringOpensAt, edition.VolunteeringClosesAt);

        var email = request.Email.Trim();
        if (!emailLimiter.TryAcquire("volunteer", email))
            return ServiceError.TooManyRequests("Too many attempts for this email. Please try again later.");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RegisterOnceAsync(edition, email, request, ct);
            }
            catch (DbUpdateException ex) when (attempt == 1 && ex.IsUniqueViolation())
            {
                // The same email was submitted twice at once: the retry finds the first registration.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<ServiceResult<VolunteerRegistration>> RegisterOnceAsync(
        Event edition, string email, RegisterVolunteerRequest request, CancellationToken ct)
    {
        var existing = await db.Volunteers.AsNoTracking().Include(v => v.Department)
            .FirstOrDefaultAsync(v => v.EventId == edition.Id && v.Email == email, ct);
        if (existing is not null)
        {
            if (request.KeepMeUpdated)
            {
                await subscribers.OptInAsync(email, SubscriberSource.Volunteer, edition.Id, ct);
                await db.SaveChangesAsync(ct);
            }
            // Someone staff removed doesn't get the group link back.
            var link = existing.Status == VolunteerStatus.Removed ? null : existing.Department.WhatsappUrl;
            return new VolunteerRegistration(new VolunteerRegisteredResponse(existing.Department.Name, link, AlreadyRegistered: true), Created: false);
        }

        var errors = new Dictionary<string, string[]>();

        var department = await db.VolunteerDepartments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == request.DepartmentId && d.EventId == edition.Id && d.IsActive, ct);
        if (department is null)
            errors["departmentId"] = ["Choose one of the teams listed."];
        else if (department.IsOther && string.IsNullOrWhiteSpace(request.OtherDepartmentDetails))
            errors["otherDepartmentDetails"] = ["Tell us what you would like to help with."];

        var country = request.CountryCode.Trim().ToUpperInvariant();
        string? stateName = null;
        if (!States.IsSupportedCountry(country))
            errors["countryCode"] = ["Volunteering is open to people in Nigeria for now."];
        else if ((stateName = States.Find(country, request.State)) is null)
            errors["state"] = ["Choose a state from the list."];

        if (!PhoneNumber.TryNormalize(request.PhoneNumber, out var phone))
            errors["phoneNumber"] = ["Enter a valid WhatsApp number, e.g. 0803 123 4567."];

        if (errors.Count > 0) return ServiceError.Validation(errors);

        db.Volunteers.Add(new Volunteer
        {
            EventId = edition.Id,
            DepartmentId = department!.Id,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Gender = request.Gender,
            Email = email,
            PhoneNumber = phone,
            CountryCode = country,
            State = stateName!,
            City = request.City.Trim(),
            OtherDepartmentDetails = department.IsOther ? request.OtherDepartmentDetails!.Trim() : null,
        });
        if (request.KeepMeUpdated)
            await subscribers.OptInAsync(email, SubscriberSource.Volunteer, edition.Id, ct);
        await db.SaveChangesAsync(ct);   // volunteer and mailing-list entry together

        return new VolunteerRegistration(new VolunteerRegisteredResponse(department.Name, department.WhatsappUrl, AlreadyRegistered: false), Created: true);
    }

    // ---------- Admin ----------

    public async Task<ServiceResult<PagedResponse<VolunteerListItemResponse>>> ListAsync(VolunteerListQuery query, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == query.EditionId, ct))
            return ServiceError.NotFound("Edition");

        var filtered = Filter(query);
        var total = await filtered.CountAsync(ct);
        var items = await filtered
            .OrderByDescending(v => v.CreatedAt).ThenBy(v => v.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(v => new VolunteerListItemResponse(
                v.Id, v.FirstName, v.LastName, v.Gender, v.Email, v.PhoneNumber,
                v.DepartmentId, v.Department.Name, v.State, v.City, v.Status, v.CreatedAt))
            .ToListAsync(ct);

        return new PagedResponse<VolunteerListItemResponse>(items, query.Page, query.PageSize, total);
    }

    public async Task<ServiceResult<VolunteerResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var v = await db.Volunteers.AsNoTracking().Include(x => x.Department).FirstOrDefaultAsync(x => x.Id == id, ct);
        return v is null ? ServiceError.NotFound("Volunteer") : v.ToResponse();
    }

    public async Task<ServiceResult<VolunteerResponse>> UpdateStatusAsync(Guid id, UpdateVolunteerStatusRequest request, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Status))
            return ServiceError.Validation("status", "Choose Registered, Confirmed or Removed.");

        var v = await db.Volunteers.Include(x => x.Department).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return ServiceError.NotFound("Volunteer");

        var from = v.Status;
        if (from != request.Status)
        {
            v.Status = request.Status;
            await db.SaveChangesAsync(ct);
            actionLog.Write("VolunteerStatusChanged", nameof(Volunteer), v.Id, new { From = from, To = v.Status });
        }
        return v.ToResponse();
    }

    /// <summary>
    /// The filtered list as CSV for spreadsheets. Text that a spreadsheet would run as a formula is escaped.
    /// Dates are Lagos time. Every export is written to the admin action log with its row count.
    /// </summary>
    public async Task<ServiceResult<CsvFile>> ExportCsvAsync(VolunteerFilter filter, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == filter.EditionId, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var rows = await Filter(filter)
            .OrderBy(v => v.Department.Name).ThenBy(v => v.LastName).ThenBy(v => v.FirstName)
            .Select(v => new
            {
                v.FirstName, v.LastName, v.Gender, v.Email, v.PhoneNumber, Team = v.Department.Name,
                v.OtherDepartmentDetails, v.State, v.City, v.CountryCode, v.Status, v.CreatedAt,
            })
            .ToListAsync(ct);

        var stream = new MemoryStream();
        var options = new CsvWriterOptions
        {
            Injection = CsvInjection.Escape,
            WriteByteOrderMark = true,               // so Excel reads names with accents correctly
            FormatProvider = CultureInfo.InvariantCulture,
        };
        await using (var csv = CsvWriter.Create(stream, options, leaveOpen: true))
        {
            csv.WriteHeader("First name", "Last name", "Gender", "Email", "WhatsApp number", "Team",
                "What they'd like to help with", "State", "City", "Country", "Status", "Registered (Lagos time)");
            foreach (var r in rows)
            {
                csv.WriteRecord(r.FirstName, r.LastName, r.Gender.ToString(), r.Email, r.PhoneNumber, r.Team,
                    r.OtherDepartmentDetails, r.State, r.City, r.CountryCode, r.Status.ToString(),
                    LagosTime.ToLagos(r.CreatedAt).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            }
        }

        actionLog.Write("VolunteersExported", nameof(Event), edition.Id, new
        {
            Count = rows.Count, filter.DepartmentId, filter.Status, filter.Gender, filter.State,
            Searched = !string.IsNullOrWhiteSpace(filter.Search),
        });

        var fileName = $"volunteers-{edition.Slug}-{LagosTime.ToLagos(Now):yyyyMMdd-HHmm}.csv";
        return new CsvFile(stream.ToArray(), fileName, rows.Count);
    }

    // ---------- Helpers ----------

    private IQueryable<Volunteer> Filter(VolunteerFilter f)
    {
        var q = db.Volunteers.AsNoTracking().Where(v => v.EventId == f.EditionId);
        if (f.DepartmentId is { } departmentId) q = q.Where(v => v.DepartmentId == departmentId);
        if (f.Status is { } status) q = q.Where(v => v.Status == status);
        if (f.Gender is { } gender) q = q.Where(v => v.Gender == gender);
        if (!string.IsNullOrWhiteSpace(f.State)) { var s = f.State.Trim(); q = q.Where(v => v.State == s); }

        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var term = f.Search.Trim();
            var pattern = $"%{EscapeLike(term)}%";
            // "0803 123 4567" finds the stored +2348031234567.
            var phone = PhoneNumber.TryNormalize(term, out var normalized) ? normalized : null;
            q = q.Where(v =>
                EF.Functions.ILike(v.FirstName, pattern, @"\") ||
                EF.Functions.ILike(v.LastName, pattern, @"\") ||
                EF.Functions.ILike(v.FirstName + " " + v.LastName, pattern, @"\") ||
                EF.Functions.ILike(v.Email, pattern, @"\") ||
                EF.Functions.ILike(v.PhoneNumber, pattern, @"\") ||
                EF.Functions.ILike(v.City, pattern, @"\") ||
                (phone != null && v.PhoneNumber == phone));
        }
        return q;
    }

    private static string EscapeLike(string value) =>
        value.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
