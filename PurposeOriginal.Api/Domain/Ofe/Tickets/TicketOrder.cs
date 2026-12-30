using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Payments;

namespace PurposeOriginal.Api.Domain.Ofe.Tickets;

/// <summary>
/// One booking: "Order" in code, "Registration" on screens. The reference works like a password: whoever has it can
/// see the tickets and their QR codes, so it is long, random and never shown in lists meant for the public.
/// </summary>
public class TicketOrder : BaseEntity
{
    public Guid TicketTypeId { get; set; }
    public TicketType TicketType { get; set; } = null!;
    public string Reference { get; set; } = "";     // ours: in the confirmation link and the Paystack callback URL
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";         // citext
    public string PhoneNumber { get; set; } = "";   // E.164
    public int Quantity { get; set; }
    public long AmountKobo { get; set; }            // price x quantity when ordered; 0 = free
    public TicketOrderStatus Status { get; set; }
    public DateTime? ReservedUntil { get; set; }    // paid orders: when the hold ends
    public DateTime? PaidAt { get; set; }
    /// <summary>Set when staff should look at the order, e.g. "Paid after the hold ended". Cleared by staff.</summary>
    public string? ReviewReason { get; set; }
    /// <summary>Refunds: the money goes back in Paystack; here staff record it, which voids the tickets.</summary>
    public Guid? RefundedByUserId { get; set; }
    public DateTime? RefundedAt { get; set; }
    public List<Ticket> Tickets { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];   // one per Paystack attempt

    public string FullName => $"{FirstName} {LastName}";
}
