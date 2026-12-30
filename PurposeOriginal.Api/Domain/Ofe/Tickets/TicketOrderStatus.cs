namespace PurposeOriginal.Api.Domain.Ofe.Tickets;

/// <summary>
/// Reserved: places held while the buyer pays (paid types only). Paid: tickets issued (free orders are Paid at once).
/// Expired: the hold ran out unpaid; places released. Cancelled: the payment couldn't be started; places released.
/// Refunded: tickets void, money returned in Paystack (milestone 5).
/// </summary>
public enum TicketOrderStatus { Reserved, Paid, Expired, Cancelled, Refunded }
