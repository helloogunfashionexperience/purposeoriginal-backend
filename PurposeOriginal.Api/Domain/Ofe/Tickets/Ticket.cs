using PurposeOriginal.Api.Domain.Common;

namespace PurposeOriginal.Api.Domain.Ofe.Tickets;

/// <summary>One place at the event: an order of 3 VIP tickets has tickets 1, 2 and 3, each with its own QR code.</summary>
public class Ticket : BaseEntity
{
    public Guid OrderId { get; set; }
    public TicketOrder Order { get; set; } = null!;
    public int Number { get; set; }                 // "Ticket 2 of 3"
    public string QrToken { get; set; } = "";       // what the QR code holds: 128-bit random, unique
    public string HolderName { get; set; } = "";    // the buyer's name (attendee names per ticket can come later)
    public TicketStatus Status { get; set; } = TicketStatus.Valid;
    public DateTime? CheckedInAt { get; set; }
    public Guid? CheckedInByUserId { get; set; }
}
