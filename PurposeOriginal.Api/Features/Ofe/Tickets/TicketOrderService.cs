using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Payments;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Tickets.Dtos;
using PurposeOriginal.Api.Features.Payments;
using PurposeOriginal.Api.Features.Subscribers;
using PurposeOriginal.Api.Infrastructure.Abuse;
using PurposeOriginal.Api.Infrastructure.Common;
using PurposeOriginal.Api.Infrastructure.Payments;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>
/// Public ticket booking (TKT-01 to TKT-05). Free: one place per email per type, issued at once. Paid: places held for
/// Tickets:HoldMinutes while the buyer pays on Paystack; tickets are issued when Paystack confirms the money.
/// </summary>
public sealed class TicketOrderService(
    AppDbContext db,
    TimeProvider time,
    TicketIssuer issuer,
    PaymentService payments,
    IPaystackClient paystack,
    SubscriberService subscribers,
    EmailRateLimiter emailLimiter,
    IOptions<TicketOptions> options,
    ILogger<TicketOrderService> logger)
{
    public const int MaxPaidTicketsPerEmailPerEdition = 10;
    public const int MaxPaymentAttemptsPerOrder = 5;
    public const string SoldOutCode = "sold_out";
    public const string AlreadyPaidCode = "already_paid";
    public const string HoldEndedCode = "hold_ended";

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<TicketOrderCreatedResponse>> CreateAsync(string slug, CreateTicketOrderRequest request, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Slug == slug && e.Status == EventStatus.Published, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var state = FormSchedule.GetState(edition, OfeForm.Registration, Now);
        if (state != FormState.Open)
            return PublicForm.NotOpen(state, edition.RegistrationOpensAt, edition.RegistrationClosesAt);

        var type = await db.TicketTypes.AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == request.TicketTypeId && t.EventId == edition.Id && t.IsActive, ct);
        if (type is null) return ServiceError.Validation("ticketTypeId", "Choose a ticket type.");

        var email = request.Email.Trim();
        if (!emailLimiter.TryAcquire("ticket", email))
            return ServiceError.TooManyRequests("Too many attempts for this email. Please try again later.");

        var errors = new Dictionary<string, string[]>();
        if (!PhoneNumber.TryNormalize(request.PhoneNumber, out var phone))
            errors["phoneNumber"] = ["Enter a valid WhatsApp number, e.g. 0803 123 4567."];
        if (request.Quantity > type.MaxPerOrder)
            errors["quantity"] = [type.IsFree ? "Free tickets are one per person." : $"You can book up to {type.MaxPerOrder} at a time."];
        if (errors.Count > 0) return ServiceError.Validation(errors);

        var order = new TicketOrder
        {
            TicketTypeId = type.Id,
            Reference = SecureTokens.Hex(),
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Email = email,
            PhoneNumber = phone,
            Quantity = request.Quantity,
            AmountKobo = type.PriceKobo * request.Quantity,
        };

        return type.IsFree
            ? await CreateFreeAsync(edition, type, order, request.KeepMeUpdated, ct)
            : await CreatePaidAsync(edition, type, order, request.KeepMeUpdated, ct);
    }

    private async Task<ServiceResult<TicketOrderCreatedResponse>> CreateFreeAsync(
        Event edition, TicketType type, TicketOrder order, bool keepMeUpdated, CancellationToken ct)
    {
        if (await ResendExistingFreeAsync(edition, type, order.Email, ct)) return AlreadyBooked();

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (!await TicketStock.TryReserveAsync(db, type.Id, order.Quantity, ct)) return SoldOut();

            db.TicketOrders.Add(order);
            issuer.Issue(order, type, edition);
            if (keepMeUpdated) await subscribers.OptInAsync(order.Email, SubscriberSource.Attendee, edition.Id, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            // The same email booked twice at once: the other request won. Send its ticket again.
            db.ChangeTracker.Clear();
            if (await ResendExistingFreeAsync(edition, type, order.Email, ct)) return AlreadyBooked();
            throw;
        }

        return new TicketOrderCreatedResponse(order.Reference, order.Status, null, null, AlreadyBooked: false);
    }

    /// <summary>If this email already has a free place of this type, queue its ticket email again.</summary>
    private async Task<bool> ResendExistingFreeAsync(Event edition, TicketType type, string email, CancellationToken ct)
    {
        var existing = await db.TicketOrders
            .FirstOrDefaultAsync(o => o.TicketTypeId == type.Id && o.Email == email && o.AmountKobo == 0, ct);
        if (existing is null) return false;
        if (existing.Status == TicketOrderStatus.Paid)
        {
            issuer.QueueEmail(existing, type, edition);
            await db.SaveChangesAsync(ct);
        }
        return true;
    }

    private async Task<ServiceResult<TicketOrderCreatedResponse>> CreatePaidAsync(
        Event edition, TicketType type, TicketOrder order, bool keepMeUpdated, CancellationToken ct)
    {
        var callbackUrl = options.Value.ConfirmationUrl(order.Reference);
        if (!paystack.IsConfigured || callbackUrl is null)
        {
            logger.LogWarning("A paid ticket was ordered but Paystack:SecretKey or Tickets:ConfirmationPageBaseUrl is not set.");
            return ServiceError.ServiceUnavailable("Paid tickets can't be bought online yet. Please try again later.");
        }

        var alreadyBooked = await db.TicketOrders
            .Where(o => o.TicketType.EventId == edition.Id && o.Email == order.Email && o.AmountKobo > 0
                        && (o.Status == TicketOrderStatus.Reserved || o.Status == TicketOrderStatus.Paid))
            .SumAsync(o => o.Quantity, ct);
        if (alreadyBooked + order.Quantity > MaxPaidTicketsPerEmailPerEdition)
            return ServiceError.Validation("quantity",
                $"Each email can book up to {MaxPaidTicketsPerEmailPerEdition} paid tickets for {edition.Name}. This email has {alreadyBooked} already.");

        order.Status = TicketOrderStatus.Reserved;
        order.ReservedUntil = Now.AddMinutes(options.Value.HoldMinutes);
        var payment = NewPayment(order);

        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            if (!await TicketStock.TryReserveAsync(db, type.Id, order.Quantity, ct)) return SoldOut();
            db.TicketOrders.Add(order);
            db.Payments.Add(payment);
            if (keepMeUpdated) await subscribers.OptInAsync(order.Email, SubscriberSource.Attendee, edition.Id, ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }

        // Outside the transaction: never hold a database lock while waiting for Paystack.
        try
        {
            var url = await paystack.InitializeAsync(order.Email, payment.AmountKobo, payment.Reference, callbackUrl, ct);
            return new TicketOrderCreatedResponse(order.Reference, order.Status, url, order.ReservedUntil, AlreadyBooked: false);
        }
        catch (PaystackException ex)
        {
            logger.LogError(ex, "Couldn't start payment {Reference}; order {OrderId} cancelled and its places released.", payment.Reference, order.Id);
            await CancelUnstartedAsync(order.Id, payment.Id, ct);
            return ServiceError.ServiceUnavailable("We couldn't start the payment. Please try again in a moment.");
        }
    }

    /// <summary>The confirmation page. A Reserved order is checked with Paystack first: never trust the redirect alone (TKT-04).</summary>
    public async Task<ServiceResult<TicketOrderResponse>> GetAsync(string reference, CancellationToken ct = default)
    {
        var order = await LoadAsync(reference, ct);
        if (order is null) return ServiceError.NotFound("Booking");

        if (order.Status is TicketOrderStatus.Reserved or TicketOrderStatus.Expired
            && LatestOpenPayment(order) is { } payment
            && await TryRecordFromPaystackAsync(payment.Reference, ct))
        {
            order = (await LoadAsync(reference, ct))!;
        }
        return ToResponse(order);
    }

    /// <summary>"Try again": a new Paystack attempt for the same order while its hold lasts.</summary>
    public async Task<ServiceResult<PaymentStartedResponse>> PayAgainAsync(string reference, CancellationToken ct = default)
    {
        var order = await LoadAsync(reference, ct);
        if (order is null) return ServiceError.NotFound("Booking");

        // The last attempt may have gone through without us hearing yet: never charge twice.
        if (order.Status == TicketOrderStatus.Reserved && LatestOpenPayment(order) is { } last
            && await TryRecordFromPaystackAsync(last.Reference, ct))
            order = (await LoadAsync(reference, ct))!;

        if (order.Status == TicketOrderStatus.Paid)
            return ServiceError.Conflict("This booking is already paid.", Code(AlreadyPaidCode));
        if (order.Status != TicketOrderStatus.Reserved || order.ReservedUntil <= Now)
            return ServiceError.Conflict("This booking's hold has ended. Please start a new booking.", Code(HoldEndedCode));
        if (order.Payments.Count >= MaxPaymentAttemptsPerOrder)
            return ServiceError.Conflict("Too many payment attempts for this booking. Please start a new booking.", Code(HoldEndedCode));

        var callbackUrl = options.Value.ConfirmationUrl(order.Reference);
        if (!paystack.IsConfigured || callbackUrl is null)
            return ServiceError.ServiceUnavailable("Paid tickets can't be bought online yet. Please try again later.");

        // Earlier attempts stay honoured if Paystack later says they succeeded.
        await db.Payments.Where(p => p.OrderId == order.Id && p.Status == PaymentStatus.Initialized)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Abandoned), ct);
        var payment = NewPayment(order);
        db.Payments.Add(payment);
        await db.SaveChangesAsync(ct);

        try
        {
            var url = await paystack.InitializeAsync(order.Email, payment.AmountKobo, payment.Reference, callbackUrl, ct);
            return new PaymentStartedResponse(url, order.ReservedUntil!.Value);
        }
        catch (PaystackException ex)
        {
            logger.LogError(ex, "Couldn't start payment {Reference} for order {OrderId}.", payment.Reference, order.Id);
            await db.Payments.Where(p => p.Id == payment.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Failed), ct);
            return ServiceError.ServiceUnavailable("We couldn't start the payment. Please try again in a moment.");
        }
    }

    /// <summary>
    /// Expires unpaid holds whose time is up and gives their places back. A payment that succeeds later is still
    /// honoured (see <see cref="PaymentService"/>). Returns how many orders expired.
    /// </summary>
    public async Task<int> ExpireHoldsAsync(CancellationToken ct = default)
    {
        var expired = 0;
        var due = await db.TicketOrders
            .Where(o => o.Status == TicketOrderStatus.Reserved && o.ReservedUntil < Now)
            .OrderBy(o => o.ReservedUntil).Select(o => o.Id).Take(200).ToListAsync(ct);

        foreach (var id in due)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await TicketStock.LockOrderAsync(db, id, ct);
            var order = await db.TicketOrders.SingleAsync(o => o.Id == id, ct);
            if (order.Status != TicketOrderStatus.Reserved || order.ReservedUntil >= Now) continue;   // paid meanwhile

            order.Status = TicketOrderStatus.Expired;
            await TicketStock.ReleaseAsync(db, order.TicketTypeId, order.Quantity, ct);
            await db.Payments.Where(p => p.OrderId == id && p.Status == PaymentStatus.Initialized)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Abandoned), ct);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
            expired++;
        }
        return expired;
    }

    // ---------- Helpers ----------

    private async Task CancelUnstartedAsync(Guid orderId, Guid paymentId, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TicketStock.LockOrderAsync(db, orderId, ct);
        var order = await db.TicketOrders.SingleAsync(o => o.Id == orderId, ct);
        if (order.Status == TicketOrderStatus.Reserved)
        {
            order.Status = TicketOrderStatus.Cancelled;
            order.ReservedUntil = null;
            await TicketStock.ReleaseAsync(db, order.TicketTypeId, order.Quantity, ct);
        }
        await db.Payments.Where(p => p.Id == paymentId && p.Status == PaymentStatus.Initialized)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, PaymentStatus.Failed), ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Asks Paystack about a payment and records it if it succeeded. Paystack being down is not an error here.</summary>
    private async Task<bool> TryRecordFromPaystackAsync(string paymentReference, CancellationToken ct)
    {
        if (!paystack.IsConfigured) return false;
        try
        {
            var transaction = await paystack.VerifyAsync(paymentReference, ct);
            if (transaction is null || !transaction.Succeeded) return false;
            await payments.RecordAsync(transaction, ct);
            db.ChangeTracker.Clear();
            return true;
        }
        catch (PaystackException ex)
        {
            logger.LogWarning(ex, "Couldn't verify payment {Reference} with Paystack.", paymentReference);
            return false;
        }
    }

    private Task<TicketOrder?> LoadAsync(string reference, CancellationToken ct) =>
        db.TicketOrders.AsNoTracking()
            .Include(o => o.TicketType).ThenInclude(t => t.Event)
            .Include(o => o.Tickets)
            .Include(o => o.Payments)
            .AsSplitQuery()
            .FirstOrDefaultAsync(o => o.Reference == reference, ct);

    private static Payment? LatestOpenPayment(TicketOrder order) => order.Payments
        .Where(p => p.Status is PaymentStatus.Initialized or PaymentStatus.Abandoned)
        .OrderByDescending(p => p.CreatedAt).FirstOrDefault();

    private static Payment NewPayment(TicketOrder order) => new()
    {
        OrderId = order.Id,
        Reference = $"PO-{SecureTokens.Hex(12)}",
        AmountKobo = order.AmountKobo,
    };

    private static TicketOrderResponse ToResponse(TicketOrder o) => new(
        o.Reference, o.Status,
        o.TicketType.Event.Name, o.TicketType.Event.Slug, o.TicketType.Event.StartsAt, o.TicketType.Event.EndsAt, o.TicketType.Event.Venue,
        o.TicketType.Name, o.Quantity, o.AmountKobo, o.FirstName, o.LastName,
        o.Status == TicketOrderStatus.Reserved ? o.ReservedUntil : null,
        o.Status == TicketOrderStatus.Paid
            ? o.Tickets.OrderBy(t => t.Number).Select(t => new PublicTicketResponse(t.Number, o.Quantity, t.HolderName, t.QrToken, t.Status)).ToList()
            : []);

    private static ServiceError SoldOut() => ServiceError.Conflict(
        "Sorry, there aren't enough tickets of this type left.", Code(SoldOutCode));

    private static TicketOrderCreatedResponse AlreadyBooked() =>
        new(null, TicketOrderStatus.Paid, null, null, AlreadyBooked: true);

    private static Dictionary<string, object?> Code(string code) => new() { ["code"] = code };
}
