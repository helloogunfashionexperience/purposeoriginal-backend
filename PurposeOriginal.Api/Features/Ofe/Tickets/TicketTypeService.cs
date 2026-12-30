using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Admin: an edition's ticket types (price, quantity, max per order, on/off).</summary>
public sealed class TicketTypeService(AppDbContext db, IAdminActionLog actionLog)
{
    public async Task<ServiceResult<IReadOnlyList<AdminTicketTypeResponse>>> ListAsync(Guid editionId, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == editionId, ct)) return ServiceError.NotFound("Edition");
        return await Project(db.TicketTypes.Where(t => t.EventId == editionId).OrderBy(t => t.PriceKobo).ThenBy(t => t.Name))
            .ToListAsync(ct);
    }

    public async Task<ServiceResult<AdminTicketTypeResponse>> CreateAsync(CreateTicketTypeRequest request, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == request.EditionId, ct)) return ServiceError.NotFound("Edition");
        if (Validate(request.PriceKobo, request.MaxPerOrder) is { } error) return error;

        var type = new TicketType
        {
            EventId = request.EditionId,
            Name = request.Name.Trim(),
            Description = Clean(request.Description),
            PriceKobo = request.PriceKobo,
            Quantity = request.Quantity,
            MaxPerOrder = request.MaxPerOrder,
            IsActive = request.IsActive,
        };
        db.TicketTypes.Add(type);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            return ServiceError.Conflict("This edition already has a ticket type with that name.");
        }

        actionLog.Write("TicketTypeCreated", nameof(TicketType), type.Id, new { type.Name, type.PriceKobo, type.Quantity, type.IsActive });
        return await GetAsync(type.Id, ct);
    }

    public async Task<ServiceResult<AdminTicketTypeResponse>> UpdateAsync(Guid id, UpdateTicketTypeRequest request, CancellationToken ct = default)
    {
        var type = await db.TicketTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (type is null) return ServiceError.NotFound("Ticket type");
        if (Validate(request.PriceKobo, request.MaxPerOrder) is { } error) return error;
        if (request.Quantity < type.Allocated)
            return ServiceError.Validation("quantity", $"{type.Allocated} places are already taken or held, so the quantity can't be lower.");

        var before = new { type.PriceKobo, type.Quantity, type.IsActive };
        type.Name = request.Name.Trim();
        type.Description = Clean(request.Description);
        type.PriceKobo = request.PriceKobo;
        type.Quantity = request.Quantity;
        type.MaxPerOrder = request.MaxPerOrder;
        type.IsActive = request.IsActive;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            return ServiceError.Conflict("This edition already has a ticket type with that name.");
        }
        // Only changed columns are written, so this never overwrites Allocated (changed by orders meanwhile).

        actionLog.Write("TicketTypeUpdated", nameof(TicketType), type.Id,
            new { From = before, To = new { type.PriceKobo, type.Quantity, type.IsActive } });
        return await GetAsync(type.Id, ct);
    }

    /// <summary>Only a type nobody has ordered can be deleted; otherwise switch it off.</summary>
    public async Task<ServiceResult<Success>> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var type = await db.TicketTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (type is null) return ServiceError.NotFound("Ticket type");
        if (await db.TicketOrders.AnyAsync(o => o.TicketTypeId == id, ct))
            return ServiceError.Conflict("This ticket type has orders, so it can't be deleted. Switch it off instead.");

        db.TicketTypes.Remove(type);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsForeignKeyViolation())
        {
            return ServiceError.Conflict("This ticket type just got an order, so it can't be deleted. Switch it off instead.");
        }
        actionLog.Write("TicketTypeDeleted", nameof(TicketType), id, new { type.Name });
        return Success.Value;
    }

    private async Task<ServiceResult<AdminTicketTypeResponse>> GetAsync(Guid id, CancellationToken ct) =>
        await Project(db.TicketTypes.Where(t => t.Id == id)).SingleAsync(ct);

    private static IQueryable<AdminTicketTypeResponse> Project(IQueryable<TicketType> types) =>
        types.AsNoTracking().Select(t => new AdminTicketTypeResponse(
            t.Id, t.EventId, t.Name, t.Description, t.PriceKobo, t.Quantity, t.Allocated,
            t.Orders.Where(o => o.Status == TicketOrderStatus.Paid).Sum(o => o.Quantity),
            t.MaxPerOrder, t.IsActive));

    private static ServiceError? Validate(long priceKobo, int maxPerOrder) =>
        priceKobo == 0 && maxPerOrder != 1
            ? ServiceError.Validation("maxPerOrder", "Free tickets are one per person: set the maximum per order to 1.")
            : priceKobo is > 0 and < 10_000
                ? ServiceError.Validation("priceKobo", "Paystack's minimum is ₦100 (10000 kobo). Use 0 for free tickets.")
                : null;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
