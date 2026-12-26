namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>A clock tests can set. Tests in one collection run one at a time, so setting it is safe.</summary>
public sealed class TestClock : TimeProvider
{
    public static readonly DateTimeOffset Default = new(2027, 1, 15, 12, 0, 0, TimeSpan.Zero);

    private DateTimeOffset _now = Default;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Set(DateTimeOffset now) => _now = now.ToUniversalTime();

    public void Reset() => _now = Default;
}
