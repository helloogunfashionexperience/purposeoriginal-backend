namespace PurposeOriginal.Api.Infrastructure.Common;

/// <summary>Dates are stored in UTC and shown in Africa/Lagos time (UTC+1, no daylight saving).</summary>
public static class LagosTime
{
    public static readonly TimeZoneInfo Zone = FindZone();

    public static DateTime ToLagos(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Lagos"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.CreateCustomTimeZone("Africa/Lagos", TimeSpan.FromHours(1), "Lagos", "WAT"); }
    }
}
