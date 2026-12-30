using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Event day (TKT-07): check-in by QR or by search, once per ticket, and a guest list for when the venue's internet fails.</summary>
public sealed class CheckInService(AppDbContext db, TimeProvider time, IAdminActionLog actionLog)
{
    public const string AlreadyCheckedInCode = "already_checked_in";
    public const string VoidCode = "ticket_void";

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<CheckInResponse>> CheckInAsync(CheckInRequest request, Guid staffUserId, CancellationToken ct = default)
    {
        var token = request.QrToken?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(token) && request.TicketId is null)
            return ServiceError.Validation("qrToken", "Scan a ticket or pick one from the search.");

        var tickets = ValidTickets(request.EditionId);
        tickets = string.IsNullOrEmpty(token)
            ? tickets.Where(t => t.Id == request.TicketId)
            : tickets.Where(t => t.QrToken == token);
        var ticket = await tickets
            .Select(t => new { t.Id, t.Status })
            .FirstOrDefaultAsync(ct);
        if (ticket is null) return ServiceError.NotFound("Ticket for this edition");

        if (ticket.Status == TicketStatus.Void)
            return ServiceError.Conflict("This ticket was cancelled. Don't let it in.", new Dictionary<string, object?> { ["code"] = VoidCode });

        // One atomic update: two scanners at two doors can't both admit the same ticket.
        var now = Now;
        var admitted = await db.Tickets
            .Where(t => t.Id == ticket.Id && t.Status == TicketStatus.Valid)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.Status, TicketStatus.CheckedIn)
                .SetProperty(t => t.CheckedInAt, now)
                .SetProperty(t => t.CheckedInByUserId, staffUserId)
                .SetProperty(t => t.UpdatedAt, now), ct) == 1;

        var result = await DescribeAsync(ticket.Id, ct);
        if (!admitted)
            return ServiceError.Conflict($"Already checked in{(result.CheckedInByName is null ? "" : $" by {result.CheckedInByName}")}.",
                new Dictionary<string, object?>
                {
                    ["code"] = AlreadyCheckedInCode,
                    ["checkedInAt"] = result.CheckedInAt,
                    ["checkedInByName"] = result.CheckedInByName,
                    ["holderName"] = result.HolderName,
                });

        actionLog.Write("TicketCheckedIn", nameof(Ticket), ticket.Id);
        return result;
    }

    /// <summary>Manual search at the door: name, email, WhatsApp number or the start of the booking reference. Up to 20 results.</summary>
    public async Task<ServiceResult<IReadOnlyList<CheckInSearchItemResponse>>> SearchAsync(Guid editionId, string? q, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
            return ServiceError.Validation("q", "Type at least 2 characters.");

        var term = q.Trim();
        var pattern = Search.LikePattern(term);
        var phone = PhoneNumber.TryNormalize(term, out var normalized) ? normalized : null;
        var reference = term.ToUpperInvariant();

        return await ValidTickets(editionId)
            .Where(t =>
                EF.Functions.ILike(t.HolderName, pattern, @"\") ||
                EF.Functions.ILike(t.Order.Email, pattern, @"\") ||
                EF.Functions.ILike(t.Order.PhoneNumber, pattern, @"\") ||
                t.Order.Reference.StartsWith(reference) ||
                (phone != null && t.Order.PhoneNumber == phone))
            .OrderBy(t => t.HolderName).ThenBy(t => t.Number)
            .Take(20)
            .Select(t => new CheckInSearchItemResponse(
                t.Id, t.HolderName, t.Order.Email, t.Order.PhoneNumber, t.Order.TicketType.Name, t.Number, t.Order.Quantity,
                t.Order.Reference.Substring(0, 8), t.Status, t.CheckedInAt))
            .ToListAsync(ct);
    }

    /// <summary>Every ticket that can get in, A–Z, for printing. Logged, because it lists everyone's contact details.</summary>
    public async Task<ServiceResult<CsvFile>> GuestListCsvAsync(Guid editionId, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == editionId, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var rows = await ValidTickets(editionId)
            .Where(t => t.Status != TicketStatus.Void)
            .OrderBy(t => t.HolderName).ThenBy(t => t.Order.Reference).ThenBy(t => t.Number)
            .Select(t => new
            {
                t.HolderName, Type = t.Order.TicketType.Name, t.Number, Of = t.Order.Quantity,
                t.Order.Email, t.Order.PhoneNumber, t.Order.Reference, t.Status, t.CheckedInAt,
            })
            .ToListAsync(ct);

        var file = Csv.Write(
            ["Name", "Ticket type", "Ticket", "Email", "WhatsApp number", "Booking reference", "Checked in", "Checked in at (Lagos time)"],
            rows.Select(r => new string?[]
            {
                r.HolderName, r.Type, $"{r.Number} of {r.Of}", r.Email, r.PhoneNumber, r.Reference[..8],
                r.Status == TicketStatus.CheckedIn ? "Yes" : "", Csv.Lagos(r.CheckedInAt),
            }));

        actionLog.Write("GuestListExported", nameof(Event), editionId, new { Count = rows.Count });
        return new CsvFile(file, $"guest-list-{edition.Slug}-{LagosTime.ToLagos(Now):yyyyMMdd-HHmm}.csv", rows.Count);
    }

    /// <summary>
    /// Issued tickets for this edition: paid orders, plus refunded ones (their tickets are Void), so the door can say
    /// why a ticket is refused instead of "not found".
    /// </summary>
    private IQueryable<Ticket> ValidTickets(Guid editionId) =>
        db.Tickets.AsNoTracking().Where(t => t.Order.TicketType.EventId == editionId
            && (t.Order.Status == TicketOrderStatus.Paid || t.Order.Status == TicketOrderStatus.Refunded));

    private async Task<CheckInResponse> DescribeAsync(Guid ticketId, CancellationToken ct)
    {
        var t = await db.Tickets.AsNoTracking()
            .Where(x => x.Id == ticketId)
            .Select(x => new
            {
                x.Id, x.HolderName, Type = x.Order.TicketType.Name, x.Number, Of = x.Order.Quantity, x.Status, x.CheckedInAt, x.CheckedInByUserId,
            })
            .SingleAsync(ct);
        var by = t.CheckedInByUserId is { } userId
            ? await db.Users.Where(u => u.Id == userId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync(ct)
            : null;
        return new CheckInResponse(t.Id, t.HolderName, t.Type, t.Number, t.Of, t.Status, t.CheckedInAt, by);
    }
}
