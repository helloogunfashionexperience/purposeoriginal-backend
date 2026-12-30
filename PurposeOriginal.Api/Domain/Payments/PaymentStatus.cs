namespace PurposeOriginal.Api.Domain.Payments;

/// <summary>
/// Initialized: sent to Paystack, waiting. Succeeded: Paystack confirmed the money. Failed: couldn't be started.
/// Abandoned: replaced by a newer attempt or the hold ended (it is still honoured if it succeeds later).
/// </summary>
public enum PaymentStatus { Initialized, Succeeded, Failed, Abandoned }
