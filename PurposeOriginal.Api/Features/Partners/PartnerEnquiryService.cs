using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Partners;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Partners.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Partners;

/// <summary>"Become a partner" enquiries (OFE-06): saved for the partnerships team, who follow up outside the app. No email.</summary>
public sealed class PartnerEnquiryService(
    AppDbContext db, TimeProvider time, EmailRateLimiter emailLimiter, IAdminActionLog actionLog)
{
    // ---------- Public ----------

    public async Task<ServiceResult<Success>> SubmitAsync(SubmitPartnerEnquiryRequest request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string[]>();
        string? phone = null;
        if (!string.IsNullOrWhiteSpace(request.PhoneNumber) && !PhoneNumber.TryNormalize(request.PhoneNumber, out phone))
            errors["phoneNumber"] = ["Enter a valid phone number, e.g. 0803 123 4567, or leave it empty."];

        Guid? eventId = null;
        if (!string.IsNullOrWhiteSpace(request.EditionSlug))
        {
            var slug = request.EditionSlug.Trim();
            eventId = await db.Events.Where(e => e.Slug == slug && e.Status == EventStatus.Published)
                .Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct);
            if (eventId is null) errors["editionSlug"] = ["Edition not found."];
        }
        if (errors.Count > 0) return ServiceError.Validation(errors);

        if (!emailLimiter.TryAcquire("partner", request.Email))
            return ServiceError.TooManyRequests("Too many enquiries from this email. Please try again later.");

        db.PartnerEnquiries.Add(new PartnerEnquiry
        {
            Name = request.Name.Trim(),
            Organisation = request.Organisation.Trim(),
            Email = request.Email.Trim(),
            PhoneNumber = phone,
            Message = request.Message.Trim(),
            EventId = eventId,
        });
        await db.SaveChangesAsync(ct);
        return Success.Value;
    }

    // ---------- Admin ----------

    /// <summary>Newest first.</summary>
    public async Task<PagedResponse<PartnerEnquiryListItemResponse>> ListAsync(PartnerEnquiryListQuery query, CancellationToken ct = default)
    {
        var q = db.PartnerEnquiries.AsNoTracking();
        if (query.Status is { } status) q = q.Where(p => p.Status == status);
        if (query.EditionId is { } editionId) q = q.Where(p => p.EventId == editionId);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var pattern = Search.LikePattern(query.Search.Trim());
            q = q.Where(p =>
                EF.Functions.ILike(p.Name, pattern, @"\") ||
                EF.Functions.ILike(p.Organisation, pattern, @"\") ||
                EF.Functions.ILike(p.Email, pattern, @"\"));
        }

        var total = await q.CountAsync(ct);
        var items = await q
            .OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(p => new PartnerEnquiryListItemResponse(p.Id, p.Name, p.Organisation, p.Email, p.Event!.Name, p.Status, p.CreatedAt))
            .ToListAsync(ct);
        return new PagedResponse<PartnerEnquiryListItemResponse>(items, query.Page, query.PageSize, total);
    }

    public async Task<ServiceResult<PartnerEnquiryResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var r = await Detail(id).FirstOrDefaultAsync(ct);
        return r is null ? ServiceError.NotFound("Enquiry") : r;
    }

    public async Task<ServiceResult<PartnerEnquiryResponse>> UpdateStatusAsync(
        Guid id, UpdatePartnerEnquiryStatusRequest request, Guid userId, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Status))
            return ServiceError.Validation("status", "Choose New, Contacted or Closed.");

        var p = await db.PartnerEnquiries.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return ServiceError.NotFound("Enquiry");

        var from = p.Status;
        if (from != request.Status)
        {
            p.Status = request.Status;
            p.StatusChangedByUserId = userId;
            p.StatusChangedAt = time.GetUtcNow().UtcDateTime;
            await db.SaveChangesAsync(ct);
            actionLog.Write("PartnerEnquiryStatusChanged", nameof(PartnerEnquiry), p.Id, new { From = from, To = p.Status });
        }
        return (await Detail(id).FirstAsync(ct));
    }

    private IQueryable<PartnerEnquiryResponse> Detail(Guid id) =>
        from p in db.PartnerEnquiries.AsNoTracking()
        where p.Id == id
        join u in db.Users on p.StatusChangedByUserId equals u.Id into changedBy
        from u in changedBy.DefaultIfEmpty()
        select new PartnerEnquiryResponse(
            p.Id, p.Name, p.Organisation, p.Email, p.PhoneNumber, p.Message,
            p.EventId, p.Event!.Name, p.Status,
            u == null ? null : u.FirstName + " " + u.LastName, p.StatusChangedAt, p.CreatedAt);
}
