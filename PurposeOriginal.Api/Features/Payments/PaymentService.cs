using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Payments;
using PurposeOriginal.Api.Features.Ofe.Tickets;
using PurposeOriginal.Api.Infrastructure.Payments;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Features.Payments;

public enum PaymentOutcome { NotSuccessful, UnknownReference, AlreadyRecorded, TicketsIssued, NeedsReview }

public enum WebhookResult { Accepted, BadSignature, BadPayload }

/// <summary>
/// Records what Paystack says about a payment. The webhook and the confirmation page's check both come here; the order
/// row is locked while it runs, and a payment already recorded is ignored, so each payment issues tickets once.
/// </summary>
public sealed class PaymentService(
    AppDbContext db,
    TicketIssuer issuer,
    TimeProvider time,
    IOptions<PaystackOptions> paystack,
    ILogger<PaymentService> logger)
{
    public const string PaidAfterHoldReason = "Paid after the hold ended: places were added back, check the venue capacity.";
    public const string PaidTwiceReason = "Paid twice: refund one of the payments in Paystack.";

    /// <summary>
    /// Checks the signature, then records a <c>charge.success</c>. Every genuine event is accepted (200), even one we
    /// can't match, so Paystack stops retrying; anything odd is logged.
    /// </summary>
    public async Task<WebhookResult> HandleWebhookAsync(byte[] body, string? signatureHeader, string? legacyHeader, CancellationToken ct = default)
    {
        var options = paystack.Value;
        if (!PaystackSignature.IsValid(body, signatureHeader, legacyHeader, options.WebhookSigningSecret, options.SecretKey, time.GetUtcNow()))
        {
            logger.LogWarning("Rejected a Paystack webhook with a missing or wrong signature.");
            return WebhookResult.BadSignature;
        }

        PaystackTransaction transaction;
        try
        {
            using var json = JsonDocument.Parse(body);
            var type = json.RootElement.GetProperty("event").GetString();
            if (type != "charge.success")
                return WebhookResult.Accepted;   // nothing else matters for tickets
            transaction = PaystackClient.ToTransaction(json.RootElement.GetProperty("data"));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            logger.LogWarning(ex, "Couldn't read a signed Paystack webhook.");
            return WebhookResult.BadPayload;
        }

        var outcome = await RecordAsync(transaction, ct);
        if (outcome == PaymentOutcome.UnknownReference)
            logger.LogWarning("Paystack reported a payment we don't know: {Reference}.", transaction.Reference);
        return WebhookResult.Accepted;
    }

    public async Task<PaymentOutcome> RecordAsync(PaystackTransaction transaction, CancellationToken ct = default)
    {
        if (!transaction.Succeeded) return PaymentOutcome.NotSuccessful;

        var orderId = await db.Payments.Where(p => p.Reference == transaction.Reference)
            .Select(p => (Guid?)p.OrderId).FirstOrDefaultAsync(ct);
        if (orderId is null) return PaymentOutcome.UnknownReference;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await TicketStock.LockOrderAsync(db, orderId.Value, ct);

        // Read after taking the lock, so a second caller sees what the first one saved.
        var payment = await db.Payments.SingleAsync(p => p.Reference == transaction.Reference, ct);
        if (payment.Status == PaymentStatus.Succeeded) return PaymentOutcome.AlreadyRecorded;
        var order = await db.TicketOrders.Include(o => o.TicketType).ThenInclude(t => t.Event).SingleAsync(o => o.Id == orderId, ct);

        payment.Status = PaymentStatus.Succeeded;
        payment.PaidAt = time.GetUtcNow().UtcDateTime;
        payment.RawPayload = transaction.RawJson;

        PaymentOutcome outcome;
        if (transaction.AmountKobo != payment.AmountKobo || !string.Equals(transaction.Currency, payment.Currency, StringComparison.OrdinalIgnoreCase))
        {
            order.ReviewReason = $"Paystack reported {transaction.AmountKobo} kobo {transaction.Currency}, but {payment.AmountKobo} kobo {payment.Currency} was due. No tickets issued.";
            logger.LogWarning("Payment {Reference} amount or currency doesn't match; order {OrderId} flagged.", payment.Reference, order.Id);
            outcome = PaymentOutcome.NeedsReview;
        }
        else
        {
            switch (order.Status)
            {
                case TicketOrderStatus.Reserved:
                    issuer.Issue(order, order.TicketType, order.TicketType.Event);
                    outcome = PaymentOutcome.TicketsIssued;
                    break;
                case TicketOrderStatus.Expired or TicketOrderStatus.Cancelled:
                    // The money arrived after the hold was released: honour it.
                    await TicketStock.ForceReserveAsync(db, order.TicketTypeId, order.Quantity, ct);
                    order.ReviewReason = PaidAfterHoldReason;
                    issuer.Issue(order, order.TicketType, order.TicketType.Event);
                    outcome = PaymentOutcome.TicketsIssued;
                    break;
                case TicketOrderStatus.Paid:
                    order.ReviewReason = PaidTwiceReason;
                    outcome = PaymentOutcome.NeedsReview;
                    break;
                default:
                    order.ReviewReason = $"Payment received for a {order.Status} order: check it in Paystack.";
                    outcome = PaymentOutcome.NeedsReview;
                    break;
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        logger.LogInformation("Payment {Reference} recorded for order {OrderId}: {Outcome}.", payment.Reference, order.Id, outcome);
        return outcome;
    }
}
