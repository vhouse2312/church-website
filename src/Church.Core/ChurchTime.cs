using System.Globalization;

namespace Church.Core;

/// <summary>Converts between stored UTC times and the church's time zone.</summary>
public static class ChurchTime
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    public static TimeZoneInfo Resolve(string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone))
        {
            return zone;
        }

        return TimeZoneInfo.Utc;
    }

    public static bool IsValid(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _);

    public static DateTime ToLocal(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);

    /// <summary>
    /// Church-local wall time → UTC. A time that doesn't exist (the hour skipped when clocks spring
    /// forward) is moved forward by the gap, as people would read it.
    /// </summary>
    public static DateTime ToUtc(DateTime local, TimeZoneInfo zone)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    public static DateOnly Today(TimeProvider clock, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(ToLocal(clock.GetUtcNow().UtcDateTime, zone));

    /// <summary>e.g. "Mar 4, 2026 2:05 PM".</summary>
    public static string Format(DateTime utc, TimeZoneInfo zone) =>
        ToLocal(utc, zone).ToString("MMM d, yyyy h:mm tt", Culture);

    /// <summary>e.g. "2:05 PM".</summary>
    public static string FormatTime(DateTime local) => local.ToString("h:mm tt", Culture);

    /// <summary>e.g. "Sunday, March 4".</summary>
    public static string FormatLongDate(DateOnly date) => date.ToString("dddd, MMMM d", Culture);
}
