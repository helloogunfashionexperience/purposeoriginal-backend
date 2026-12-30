using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Tickets;

/// <summary>
/// A kind of place at an edition, e.g. Regular (free) or VIP (paid). Sales dates are the edition's registration dates.
/// </summary>
public class TicketType : BaseEntity
{
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public string Name { get; set; } = "";          // "Regular", "VIP"; unique per edition
    public string? Description { get; set; }
    public long PriceKobo { get; set; }             // 0 = free. Orders keep the price they were made at.
    public int Quantity { get; set; }               // places available in total (venue capacity matters, even for free)
    public int Allocated { get; set; }              // paid tickets plus active holds; only changed by atomic updates
    public int MaxPerOrder { get; set; } = 1;       // free types: always 1
    public bool IsActive { get; set; } = true;      // off = hidden from the public site (e.g. VIP until pricing is final)
    public List<TicketOrder> Orders { get; set; } = [];

    public bool IsFree => PriceKobo == 0;
    public bool IsSoldOut => Allocated >= Quantity;
}
