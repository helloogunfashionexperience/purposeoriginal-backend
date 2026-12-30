using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Emails.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Emails;

/// <summary>Admin: the email queue. Mostly for Failed emails (6 failed tries) and sending them again.</summary>
public sealed class AdminEmailService(AppDbContext db, TimeProvider time, IAdminActionLog actionLog)
{
    public async Task<PagedResponse<OutboundEmailResponse>> ListAsync(OutboundEmailListQuery query, CancellationToken ct = default)
    {
        var emails = db.OutboundEmails.AsNoTracking().Where(e => e.Status == query.Status);
        if (query.Template is { } template) emails = emails.Where(e => e.Template == template);
        if (!string.IsNullOrWhiteSpace(query.Search))
            emails = emails.Where(e => EF.Functions.ILike(e.ToEmail, Search.LikePattern(query.Search.Trim()), @"\"));

        var total = await emails.CountAsync(ct);
        var items = await emails
            .OrderByDescending(e => e.UpdatedAt).ThenBy(e => e.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(e => new OutboundEmailResponse(
                e.Id, e.ToEmail, e.ToName, e.Template, e.Subject, e.Status, e.Attempts, e.LastError, e.NextAttemptAt, e.CreatedAt, e.SentAt))
            .ToListAsync(ct);
        return new PagedResponse<OutboundEmailResponse>(items, query.Page, query.PageSize, total);
    }

    /// <summary>Puts one Failed email back in the queue with a fresh set of tries. 409 if it isn't Failed.</summary>
    public async Task<ServiceResult<OutboundEmailResponse>> RetryAsync(Guid id, CancellationToken ct = default)
    {
        var email = await db.OutboundEmails.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (email is null) return ServiceError.NotFound("Email");
        if (email.Status != OutboundEmailStatus.Failed)
            return ServiceError.Conflict("Only failed emails can be sent again.");

        email.Status = OutboundEmailStatus.Pending;
        email.Attempts = 0;
        email.NextAttemptAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        actionLog.Write("EmailRetried", nameof(OutboundEmail), id);

        return new OutboundEmailResponse(email.Id, email.ToEmail, email.ToName, email.Template, email.Subject, email.Status,
            email.Attempts, email.LastError, email.NextAttemptAt, email.CreatedAt, email.SentAt);
    }

    /// <summary>Every Failed email back in the queue, e.g. after the email provider was down. Returns how many.</summary>
    public async Task<RetryFailedEmailsResponse> RetryAllFailedAsync(CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var count = await db.OutboundEmails.Where(e => e.Status == OutboundEmailStatus.Failed)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.Status, OutboundEmailStatus.Pending)
                .SetProperty(e => e.Attempts, 0)
                .SetProperty(e => e.NextAttemptAt, now)
                .SetProperty(e => e.UpdatedAt, now), ct);
        actionLog.Write("FailedEmailsRetried", nameof(OutboundEmail), null, new { Count = count });
        return new RetryFailedEmailsResponse(count);
    }
}
