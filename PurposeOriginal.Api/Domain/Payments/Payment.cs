using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Tickets;

namespace PurposeOriginal.Api.Domain.Payments;

/// <summary>
/// One Paystack attempt for an order. Paystack needs a new reference for every transaction, so "Try again" creates a
/// new row while the order keeps its own reference. (Phase 2: marketplace orders may need payments too.)
/// </summary>
public class Payment : BaseEntity
{
    public Guid OrderId { get; set; }
    public TicketOrder Order { get; set; } = null!;
    public string Gateway { get; set; } = "paystack";
    public string Reference { get; set; } = "";     // what Paystack sees; unique
    public long AmountKobo { get; set; }
    public string Currency { get; set; } = "NGN";
    public PaymentStatus Status { get; set; } = PaymentStatus.Initialized;
    public DateTime? PaidAt { get; set; }
    public string? RawPayload { get; set; }         // jsonb: Paystack's last word on this attempt
}
