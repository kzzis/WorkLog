namespace WorkLog.Features.ActivityTracking;

public static class TimeUtil
{
    /// <summary>UTC instant of 00:00 local time on the given day.</summary>
    public static DateTimeOffset LocalDayStartUtc(DateOnly day, TimeZoneInfo tz)
    {
        var local = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local)) local = local.AddHours(1); // DST gap at midnight
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, tz), TimeSpan.Zero);
    }

    public static DateOnly LocalDay(DateTimeOffset utc, TimeZoneInfo tz) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, tz).DateTime);
}
