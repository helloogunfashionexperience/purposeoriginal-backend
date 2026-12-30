using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Payments;

namespace PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;

// ---------- Public ----------

/// <summary>Shown on the edition page. <c>SoldOut</c> instead of a remaining count, so sales figures stay private.</summary>
public sealed record TicketTypeResponse(Guid Id, string Name, string? Description, long PriceKobo, int MaxPerOrder, bool SoldOut);

public sealed record CreateTicketOrderRequest
{
    public required Guid TicketTypeId { get; init; }
    /// <summary>Free tickets: always 1. Paid: up to the type's maximum per order.</summary>
    [Range(1, 10)] public int Quantity { get; init; } = 1;
    [Required, StringLength(100)] public required string FirstName { get; init; }
    [Required, StringLength(100)] public required string LastName { get; init; }
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    /// <summary>WhatsApp number, any common format; stored as +234...</summary>
    [Required, StringLength(30)] public required string PhoneNumber { get; init; }
    /// <summary>The unticked "Keep me updated about OFE" box.</summary>
    public bool KeepMeUpdated { get; init; }
    public string? TurnstileToken { get; init; }
}

/// <summary>
/// Free: <c>Status</c> Paid; open the confirmation page with <c>Reference</c>. Paid: <c>Status</c> Reserved; send the
/// buyer to <c>AuthorizationUrl</c> (Paystack) before <c>ReservedUntil</c>.
/// <c>AlreadyBooked</c>: this email already has a free place of this type; the ticket email was sent again and no
/// reference is returned (so typing someone's email never reveals their ticket).
/// </summary>
public sealed record TicketOrderCreatedResponse(
    string? Reference, TicketOrderStatus Status, string? AuthorizationUrl, DateTime? ReservedUntil, bool AlreadyBooked);

/// <summary>"Try again" on the confirmation page: a fresh Paystack checkout for the same order.</summary>
public sealed record PaymentStartedResponse(string AuthorizationUrl, DateTime ReservedUntil);

/// <summary>The confirmation page. <c>Tickets</c> (with QR tokens) only once Paid.</summary>
public sealed record TicketOrderResponse(
    string Reference,
    TicketOrderStatus Status,
    string EditionName,
    string EditionSlug,
    DateTime StartsAt,
    DateTime EndsAt,
    string? Venue,
    string TicketTypeName,
    int Quantity,
    long AmountKobo,
    string FirstName,
    string LastName,
    DateTime? ReservedUntil,
    IReadOnlyList<PublicTicketResponse> Tickets);

/// <summary>Draw <c>QrToken</c> as the QR code. "Ticket 2 of 3" = Number of Of.</summary>
public sealed record PublicTicketResponse(int Number, int Of, string HolderName, string QrToken, TicketStatus Status);

// ---------- Admin: ticket types ----------

public sealed record AdminTicketTypeResponse(
    Guid Id, Guid EditionId, string Name, string? Description, long PriceKobo, int Quantity, int Allocated,
    int Sold, int MaxPerOrder, bool IsActive);

public sealed record CreateTicketTypeRequest
{
    public required Guid EditionId { get; init; }
    [Required, StringLength(100, MinimumLength = 2)] public required string Name { get; init; }
    [StringLength(500)] public string? Description { get; init; }
    /// <summary>In kobo: ₦20,000 = 2000000. 0 = free (then MaxPerOrder must be 1).</summary>
    [Range(0, 1_000_000_000)] public required long PriceKobo { get; init; }
    [Range(0, 1_000_000)] public required int Quantity { get; init; }
    [Range(1, 10)] public int MaxPerOrder { get; init; } = 1;
    public bool IsActive { get; init; } = true;
}

/// <summary>A new price applies to new orders only. Quantity can't go below the places already taken.</summary>
public sealed record UpdateTicketTypeRequest
{
    [Required, StringLength(100, MinimumLength = 2)] public required string Name { get; init; }
    [StringLength(500)] public string? Description { get; init; }
    [Range(0, 1_000_000_000)] public required long PriceKobo { get; init; }
    [Range(0, 1_000_000)] public required int Quantity { get; init; }
    [Range(1, 10)] public required int MaxPerOrder { get; init; }
    public required bool IsActive { get; init; }
}

// ---------- Admin: orders ----------

public record TicketOrderFilter
{
    [BindRequired] public Guid EditionId { get; init; }
    public Guid? TicketTypeId { get; init; }
    public TicketOrderStatus? Status { get; init; }
    /// <summary>Only orders with a review reason (e.g. paid after the hold ended, paid twice).</summary>
    public bool? NeedsReview { get; init; }
    /// <summary>Matches name, email, WhatsApp number (any format) or the order reference.</summary>
    [StringLength(200)] public string? Search { get; init; }
}

public sealed record TicketOrderListQuery : TicketOrderFilter
{
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed record TicketOrderListItemResponse(
    Guid Id, string Reference, string FirstName, string LastName, string Email, string PhoneNumber,
    string TicketTypeName, int Quantity, long AmountKobo, TicketOrderStatus Status, string? ReviewReason,
    DateTime CreatedAt, DateTime? PaidAt);

/// <summary>No QR tokens: staff check people in by scanning, not by copying tickets.</summary>
public sealed record AdminTicketOrderResponse(
    Guid Id, Guid EditionId, string Reference, string FirstName, string LastName, string Email, string PhoneNumber,
    Guid TicketTypeId, string TicketTypeName, int Quantity, long AmountKobo, TicketOrderStatus Status,
    DateTime? ReservedUntil, DateTime? PaidAt, string? ReviewReason, DateTime CreatedAt,
    DateTime? RefundedAt, string? RefundedByName,
    IReadOnlyList<AdminTicketResponse> Tickets,
    IReadOnlyList<PaymentAttemptResponse> Payments);

public sealed record AdminTicketResponse(
    Guid Id, int Number, string HolderName, TicketStatus Status, DateTime? CheckedInAt, string? CheckedInByName);

public sealed record PaymentAttemptResponse(string Reference, long AmountKobo, PaymentStatus Status, DateTime CreatedAt, DateTime? PaidAt);

/// <summary>
/// Records a refund made in the Paystack dashboard (Transactions → the payment → Refund). Voids every ticket and puts
/// the places back on sale. Paid orders only, and not once a ticket has been checked in.
/// </summary>
public sealed record RefundTicketOrderRequest
{
    /// <summary>Why, for the admin log (e.g. "Event clash, refunded in Paystack on 3 Feb").</summary>
    [StringLength(500)] public string? Reason { get; init; }
}

// ---------- Admin: check-in ----------

/// <summary>Scan (<c>QrToken</c>) or pick from a search (<c>TicketId</c>). The edition stops last year's tickets working.</summary>
public sealed record CheckInRequest
{
    public required Guid EditionId { get; init; }
    [StringLength(64)] public string? QrToken { get; init; }
    public Guid? TicketId { get; init; }
}

public sealed record CheckInResponse(
    Guid TicketId, string HolderName, string TicketTypeName, int Number, int Of, TicketStatus Status,
    DateTime? CheckedInAt, string? CheckedInByName);

public sealed record CheckInSearchItemResponse(
    Guid TicketId, string HolderName, string Email, string PhoneNumber, string TicketTypeName, int Number, int Of,
    string OrderReference, TicketStatus Status, DateTime? CheckedInAt);
