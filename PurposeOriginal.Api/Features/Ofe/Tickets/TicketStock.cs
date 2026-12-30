using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>
/// Places are taken and given back with single atomic UPDATEs, so parallel orders can never oversell.
/// Run these inside the caller's transaction, with the order change, so stock and orders always agree.
/// </summary>
public static class TicketStock
{
    /// <summary>Takes <paramref name="quantity"/> places if the type is active and that many are left.</summary>
    public static async Task<bool> TryReserveAsync(AppDbContext db, Guid ticketTypeId, int quantity, CancellationToken ct) =>
        await db.TicketTypes
            .Where(t => t.Id == ticketTypeId && t.IsActive && t.Allocated + quantity <= t.Quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Allocated, t => t.Allocated + quantity), ct) == 1;

    /// <summary>Gives places back (expired or cancelled hold).</summary>
    public static Task ReleaseAsync(AppDbContext db, Guid ticketTypeId, int quantity, CancellationToken ct) =>
        db.TicketTypes
            .Where(t => t.Id == ticketTypeId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Allocated, t => t.Allocated >= quantity ? t.Allocated - quantity : 0), ct);

    /// <summary>Takes places back for money already received after the hold ended, even if that oversells.</summary>
    public static Task ForceReserveAsync(AppDbContext db, Guid ticketTypeId, int quantity, CancellationToken ct) =>
        db.TicketTypes
            .Where(t => t.Id == ticketTypeId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Allocated, t => t.Allocated + quantity), ct);

    /// <summary>Locks one order row until the transaction ends, so a webhook, the confirmation page and the expiry job never race.</summary>
    public static Task LockOrderAsync(AppDbContext db, Guid orderId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM ticket_orders WHERE id = {orderId} FOR UPDATE", ct);
}
