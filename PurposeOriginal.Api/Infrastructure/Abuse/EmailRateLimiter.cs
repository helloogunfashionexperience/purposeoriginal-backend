using Microsoft.Extensions.Caching.Memory;

namespace PurposeOriginal.Api.Infrastructure.Abuse;

/// <summary>
/// A per-email limit on public forms, on top of the per-IP limit: stops one address being hammered from many IPs.
/// In memory, so each copy of the backend counts separately (fine for the MVP's single instance).
/// Limit from RateLimits:PerEmailPer10Minutes (default 5).
/// </summary>
public sealed class EmailRateLimiter(IMemoryCache cache, IConfiguration config)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private readonly int _limit = config.GetValue("RateLimits:PerEmailPer10Minutes", 5);
    private readonly Lock _gate = new();

    /// <summary>Counts one attempt for this form and email; false once the limit is reached.</summary>
    public bool TryAcquire(string form, string email)
    {
        var key = $"email-limit:{form}:{email.Trim().ToLowerInvariant()}";
        lock (_gate)
        {
            var count = cache.GetOrCreate(key, e => { e.AbsoluteExpirationRelativeToNow = Window; return new Counter(); })!;
            count.Value++;
            return count.Value <= _limit;
        }
    }

    private sealed class Counter { public int Value; }
}
