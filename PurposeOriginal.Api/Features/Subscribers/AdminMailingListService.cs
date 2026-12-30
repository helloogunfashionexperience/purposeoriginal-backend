using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Subscribers.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Subscribers;

/// <summary>
/// Admin: the OFE mailing list (OFE-10, ADM-06). An audience is subscribed people, optionally narrowed to those who
/// volunteered, applied as a model or hold a ticket, matched by email. Sending to an audience comes later.
/// </summary>
public sealed class AdminMailingListService(AppDbContext db, TimeProvider time, IAdminActionLog actionLog)
{
    public async Task<ServiceResult<PagedResponse<MailingListItemResponse>>> ListAsync(MailingListQuery query, CancellationToken ct = default)
    {
        if (query.EditionId is { } id && !await db.Events.AnyAsync(e => e.Id == id, ct)) return ServiceError.NotFound("Edition");

        var audience = Audience(query);
        var total = await audience.CountAsync(ct);
        var items = await audience
            .OrderByDescending(s => s.ConsentAt).ThenBy(s => s.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(s => new MailingListItemResponse(
                s.Id, s.Email, s.Source, s.SourceEvent != null ? s.SourceEvent.Name : null, s.CreatedAt, s.ConsentAt))
            .ToListAsync(ct);
        return new PagedResponse<MailingListItemResponse>(items, query.Page, query.PageSize, total);
    }

    /// <summary>The same audience as CSV, for a mailing tool. Logged, because it is a list of email addresses.</summary>
    public async Task<ServiceResult<CsvFile>> ExportCsvAsync(MailingListFilter filter, CancellationToken ct = default)
    {
        string scope = "all";
        if (filter.EditionId is { } id)
        {
            var slug = await db.Events.Where(e => e.Id == id).Select(e => e.Slug).FirstOrDefaultAsync(ct);
            if (slug is null) return ServiceError.NotFound("Edition");
            scope = slug;
        }

        var rows = await Audience(filter)
            .OrderBy(s => s.Email)
            .Select(s => new { s.Email, s.Source, Edition = s.SourceEvent != null ? s.SourceEvent.Name : null, s.CreatedAt, s.ConsentAt })
            .ToListAsync(ct);

        var file = Csv.Write(
            ["Email", "First joined from", "Edition", "Joined (Lagos time)", "Last opted in (Lagos time)"],
            rows.Select(r => new string?[] { r.Email, r.Source.ToString(), r.Edition, Csv.Lagos(r.CreatedAt), Csv.Lagos(r.ConsentAt) }));

        actionLog.Write("MailingListExported", nameof(Subscriber), null,
            new { Count = rows.Count, filter.EditionId, filter.Audience, Searched = !string.IsNullOrWhiteSpace(filter.Search) });
        var now = LagosTime.ToLagos(time.GetUtcNow().UtcDateTime);
        return new CsvFile(file, $"mailing-list-{filter.Audience.ToString().ToLowerInvariant()}-{scope}-{now:yyyyMMdd-HHmm}.csv", rows.Count);
    }

    private IQueryable<Subscriber> Audience(MailingListFilter f)
    {
        var subscribers = db.Subscribers.AsNoTracking().Where(s => s.UnsubscribedAt == null);

        var volunteers = db.Volunteers.AsQueryable();
        var models = db.ModelApplications.AsQueryable();
        var attendees = db.TicketOrders.Where(o => o.Status == TicketOrderStatus.Paid);   // not refunded, not unpaid holds
        if (f.EditionId is { } id)
        {
            volunteers = volunteers.Where(v => v.EventId == id);
            models = models.Where(m => m.Casting.EventId == id);
            attendees = attendees.Where(o => o.TicketType.EventId == id);
        }
        var volunteerEmails = volunteers.Select(v => v.Email);
        var modelEmails = models.Select(m => m.Email);
        var attendeeEmails = attendees.Select(o => o.Email);

        subscribers = f.Audience switch
        {
            MailingAudience.Volunteers => subscribers.Where(s => volunteerEmails.Contains(s.Email)),
            MailingAudience.Models => subscribers.Where(s => modelEmails.Contains(s.Email)),
            MailingAudience.Attendees => subscribers.Where(s => attendeeEmails.Contains(s.Email)),
            _ when f.EditionId is not null => subscribers.Where(s =>
                volunteerEmails.Contains(s.Email) || modelEmails.Contains(s.Email) || attendeeEmails.Contains(s.Email)),
            _ => subscribers,
        };

        if (!string.IsNullOrWhiteSpace(f.Search))
            subscribers = subscribers.Where(s => EF.Functions.ILike(s.Email, Search.LikePattern(f.Search.Trim()), @"\"));
        return subscribers;
    }
}
