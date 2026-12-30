using System.Globalization;
using CsvHelper;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Admin: ticket orders (list, filters, CSV, detail with payment attempts, resend the ticket email, clear a review flag).</summary>
public sealed class AdminTicketOrderService(
    AppDbContext db, TimeProvider time, TicketIssuer issuer, EmailRateLimiter emailLimiter, IAdminActionLog actionLog)
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<PagedResponse<TicketOrderListItemResponse>>> ListAsync(TicketOrderListQuery query, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == query.EditionId, ct)) return ServiceError.NotFound("Edition");

        var filtered = Filter(query);
        var total = await filtered.CountAsync(ct);
        var items = await filtered
            .OrderByDescending(o => o.CreatedAt).ThenBy(o => o.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(o => new TicketOrderListItemResponse(
                o.Id, o.Reference, o.FirstName, o.LastName, o.Email, o.PhoneNumber, o.TicketType.Name,
                o.Quantity, o.AmountKobo, o.Status, o.ReviewReason, o.CreatedAt, o.PaidAt))
            .ToListAsync(ct);
        return new PagedResponse<TicketOrderListItemResponse>(items, query.Page, query.PageSize, total);
    }

    public async Task<ServiceResult<AdminTicketOrderResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var o = await db.TicketOrders.AsNoTracking()
            .Include(x => x.TicketType).Include(x => x.Tickets).Include(x => x.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(x => x.Id == id, ct);
        if (o is null) return ServiceError.NotFound("Order");

        var staffIds = o.Tickets.Where(t => t.CheckedInByUserId is not null).Select(t => t.CheckedInByUserId!.Value)
            .Append(o.RefundedByUserId ?? Guid.Empty).Distinct().ToList();
        var staff = await db.Users.Where(u => staffIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FirstName + " " + u.LastName, ct);

        return new AdminTicketOrderResponse(
            o.Id, o.TicketType.EventId, o.Reference, o.FirstName, o.LastName, o.Email, o.PhoneNumber,
            o.TicketTypeId, o.TicketType.Name, o.Quantity, o.AmountKobo, o.Status,
            o.ReservedUntil, o.PaidAt, o.ReviewReason, o.CreatedAt,
            o.RefundedAt, o.RefundedByUserId is { } refundedBy ? staff.GetValueOrDefault(refundedBy) : null,
            o.Tickets.OrderBy(t => t.Number).Select(t => new AdminTicketResponse(
                t.Id, t.Number, t.HolderName, t.Status, t.CheckedInAt,
                t.CheckedInByUserId is { } by ? staff.GetValueOrDefault(by) : null)).ToList(),
            o.Payments.OrderBy(p => p.CreatedAt).Select(p => new PaymentAttemptResponse(
                p.Reference, p.AmountKobo, p.Status, p.CreatedAt, p.PaidAt)).ToList());
    }

    public const string AlreadyRefundedCode = "already_refunded";
    public const string TicketCheckedInCode = "ticket_checked_in";

    /// <summary>
    /// Records a refund already made in Paystack: the order becomes Refunded, its tickets Void (the door refuses them)
    /// and its places go back on sale. Refused once any ticket has been checked in.
    /// </summary>
    public async Task<ServiceResult<AdminTicketOrderResponse>> RefundAsync(
        Guid id, RefundTicketOrderRequest request, Guid staffUserId, CancellationToken ct = default)
    {
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            // Same lock as payments use, so a payment being recorded and a refund never interleave.
            await TicketStock.LockOrderAsync(db, id, ct);
            var order = await db.TicketOrders.FirstOrDefaultAsync(o => o.Id == id, ct);
            if (order is null) return ServiceError.NotFound("Order");
            if (order.Status == TicketOrderStatus.Refunded)
                return ServiceError.Conflict("This order is already refunded.", Code(AlreadyRefundedCode));
            if (order.Status != TicketOrderStatus.Paid || order.AmountKobo == 0)
                return ServiceError.Conflict("Only paid orders can be refunded.");

            // Void first: this locks the tickets, so a scan at the door either finished before (and is caught below)
            // or waits and then finds the ticket void.
            var now = Now;
            await db.Tickets.Where(t => t.OrderId == id && t.Status == TicketStatus.Valid)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, TicketStatus.Void).SetProperty(t => t.UpdatedAt, now), ct);
            if (await db.Tickets.AnyAsync(t => t.OrderId == id && t.Status == TicketStatus.CheckedIn, ct))
                return ServiceError.Conflict("A ticket from this order has already been checked in, so it can't be refunded here.",
                    Code(TicketCheckedInCode));   // rolled back: nothing changes

            order.Status = TicketOrderStatus.Refunded;
            order.RefundedAt = now;
            order.RefundedByUserId = staffUserId;
            await TicketStock.ReleaseAsync(db, order.TicketTypeId, order.Quantity, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        actionLog.Write("TicketOrderRefunded", nameof(TicketOrder), id, new { request.Reason });
        return await GetAsync(id, ct);
    }

    private static Dictionary<string, object?> Code(string code) => new() { ["code"] = code };

    /// <summary>Queues the ticket email again, to the order's own address only (never one typed by staff).</summary>
    public async Task<ServiceResult<Success>> ResendEmailAsync(Guid id, CancellationToken ct = default)
    {
        var order = await db.TicketOrders.AsNoTracking()
            .Include(o => o.TicketType).ThenInclude(t => t.Event)
            .FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return ServiceError.NotFound("Order");
        if (order.Status != TicketOrderStatus.Paid)
            return ServiceError.Conflict("Only paid orders have tickets to send.");
        if (!emailLimiter.TryAcquire("ticket-resend", order.Email))
            return ServiceError.TooManyRequests("This ticket was sent several times just now. Please wait a few minutes.");

        issuer.QueueEmail(order, order.TicketType, order.TicketType.Event);
        await db.SaveChangesAsync(ct);
        actionLog.Write("TicketEmailResent", nameof(TicketOrder), id);
        return Success.Value;
    }

    /// <summary>Clears the review flag once staff have dealt with it (e.g. refunded a double payment in Paystack).</summary>
    public async Task<ServiceResult<AdminTicketOrderResponse>> ResolveReviewAsync(Guid id, CancellationToken ct = default)
    {
        var order = await db.TicketOrders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return ServiceError.NotFound("Order");
        if (order.ReviewReason is not null)
        {
            var reason = order.ReviewReason;
            order.ReviewReason = null;
            await db.SaveChangesAsync(ct);
            actionLog.Write("TicketOrderReviewResolved", nameof(TicketOrder), id, new { Reason = reason });
        }
        return await GetAsync(id, ct);
    }

    public async Task<ServiceResult<CsvFile>> ExportCsvAsync(TicketOrderFilter filter, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == filter.EditionId, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var rows = await Filter(filter).Include(o => o.TicketType)
            .OrderBy(o => o.CreatedAt).ToListAsync(ct);

        var file = Csv.Write(
            ["Reference", "First name", "Last name", "Email", "WhatsApp number", "Ticket type", "Quantity",
             "Amount (NGN)", "Status", "Needs review", "Ordered (Lagos time)", "Paid (Lagos time)"],
            rows.Select(o => new string?[]
            {
                o.Reference, o.FirstName, o.LastName, o.Email, o.PhoneNumber, o.TicketType.Name, Csv.Num(o.Quantity),
                Csv.Naira(o.AmountKobo), o.Status.ToString(), o.ReviewReason, Csv.Lagos(o.CreatedAt), Csv.Lagos(o.PaidAt),
            }));

        actionLog.Write("TicketOrdersExported", nameof(Event), edition.Id,
            new { Count = rows.Count, filter.Status, filter.TicketTypeId, filter.NeedsReview, Searched = !string.IsNullOrWhiteSpace(filter.Search) });
        return new CsvFile(file, $"ticket-orders-{edition.Slug}-{LagosTime.ToLagos(Now):yyyyMMdd-HHmm}.csv", rows.Count);
    }

    private IQueryable<TicketOrder> Filter(TicketOrderFilter f)
    {
        var q = db.TicketOrders.AsNoTracking().Where(o => o.TicketType.EventId == f.EditionId);
        if (f.TicketTypeId is { } typeId) q = q.Where(o => o.TicketTypeId == typeId);
        if (f.Status is { } status) q = q.Where(o => o.Status == status);
        if (f.NeedsReview is true) q = q.Where(o => o.ReviewReason != null);
        if (f.NeedsReview is false) q = q.Where(o => o.ReviewReason == null);

        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            var term = f.Search.Trim();
            var pattern = Search.LikePattern(term);
            var phone = PhoneNumber.TryNormalize(term, out var normalized) ? normalized : null;
            var reference = term.ToUpperInvariant();
            q = q.Where(o =>
                EF.Functions.ILike(o.FirstName + " " + o.LastName, pattern, @"\") ||
                EF.Functions.ILike(o.Email, pattern, @"\") ||
                EF.Functions.ILike(o.PhoneNumber, pattern, @"\") ||
                o.Reference.StartsWith(reference) ||
                (phone != null && o.PhoneNumber == phone));
        }
        return q;
    }
}
