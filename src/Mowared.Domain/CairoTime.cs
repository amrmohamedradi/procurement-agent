namespace Mowared.Domain;

/// <summary>Moments are stored in UTC. Calendar dates mean the date in Egypt.</summary>
public static class CairoTime
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, Zone).DateTime);
}
