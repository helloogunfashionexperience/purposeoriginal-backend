using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Subscribers.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Subscribers;

/// <summary>
/// The OFE mailing list: one row per person, joined only by a tick. Someone who unsubscribed is never quietly
/// re-added; only a fresh tick re-subscribes them.
/// </summary>
public sealed class SubscriberService(AppDbContext db, TimeProvider time, EmailRateLimiter emailLimiter)
{
    /// <summary>
    /// Adds the email to the list, or refreshes its consent and clears an earlier unsubscribe.
    /// Does NOT save: forms call this so the list entry is written in the same save as the form's data.
    /// </summary>
    public async Task OptInAsync(string email, SubscriberSource source, Guid? eventId, CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var trimmed = email.Trim();
        var existing = await db.Subscribers.FirstOrDefaultAsync(s => s.Email == trimmed, ct);
        if (existing is not null)
        {
            existing.ConsentAt = now;
            existing.UnsubscribedAt = null;
            return;
        }

        db.Subscribers.Add(new Subscriber
        {
            Email = trimmed,
            Source = source,
            SourceEventId = eventId,
            ConsentAt = now,
            UnsubscribeToken = SecureTokens.New(),
        });
    }

    /// <summary>"Get OFE updates". The same answer whether or not the email was already on the list.</summary>
    public async Task<ServiceResult<Success>> SubscribeAsync(SubscribeRequest request, CancellationToken ct = default)
    {
        if (!emailLimiter.TryAcquire("subscribe", request.Email))
            return ServiceError.TooManyRequests("Too many attempts for this email. Please try again later.");

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await OptInAsync(request.Email, SubscriberSource.Direct, eventId: null, ct);
                await db.SaveChangesAsync(ct);
                return Success.Value;
            }
            catch (DbUpdateException ex) when (attempt == 1 && ex.IsUniqueViolation())
            {
                db.ChangeTracker.Clear();   // the same email arrived twice at once: the retry finds the other row
            }
        }
    }

    /// <summary>Stops all OFE mailings to this person. A POST (from a small confirm page) so link scanners can't unsubscribe people.</summary>
    public async Task<bool> UnsubscribeAsync(string token, CancellationToken ct = default)
    {
        var s = await db.Subscribers.FirstOrDefaultAsync(x => x.UnsubscribeToken == token, ct);
        if (s is null) return false;

        s.UnsubscribedAt ??= time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
