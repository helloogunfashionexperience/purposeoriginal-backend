using System.Collections.Concurrent;
using System.Text.Json;
using PurposeOriginal.Api.Infrastructure.Payments;

namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>Stands in for Paystack: records each checkout started, and answers verify with what the test set.</summary>
public sealed class FakePaystack : IPaystackClient
{
    public sealed record Checkout(string Email, long AmountKobo, string Reference, string CallbackUrl);

    public ConcurrentQueue<Checkout> Checkouts { get; } = new();
    private readonly ConcurrentDictionary<string, PaystackTransaction> _transactions = new();

    public bool IsConfigured { get; set; } = true;
    public bool FailInitialize { get; set; }

    public Task<string> InitializeAsync(string email, long amountKobo, string reference, string callbackUrl, CancellationToken ct = default)
    {
        if (FailInitialize) throw new PaystackException("Paystack is down (test).");
        Checkouts.Enqueue(new Checkout(email, amountKobo, reference, callbackUrl));
        return Task.FromResult($"https://checkout.paystack.test/{reference}");
    }

    public Task<PaystackTransaction?> VerifyAsync(string reference, CancellationToken ct = default) =>
        Task.FromResult(_transactions.TryGetValue(reference, out var t) ? t : null);

    /// <summary>What Paystack would say after the buyer paid (verify only; webhooks are sent by the test).</summary>
    public void MarkPaid(string reference, long amountKobo, string currency = "NGN") =>
        _transactions[reference] = new PaystackTransaction(reference, "success", amountKobo, currency,
            JsonSerializer.Serialize(new { reference, status = "success", amount = amountKobo, currency }));

    public Checkout LastCheckout(string email) => Checkouts.Last(c => c.Email == email);

    public void Reset()
    {
        IsConfigured = true;
        FailInitialize = false;
    }
}
