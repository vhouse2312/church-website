using System.Globalization;
using System.Text;
using Church.Core.Entities;

namespace Church.Core.Content;

public sealed record IcsEvent(
    string Uid,
    string Title,
    string? Description,
    string? Location,
    string? Url,
    EventPattern Pattern,
    TimeZoneInfo Zone);

/// <summary>
/// Builds an iCalendar (.ics) file for "Add to calendar". One-time events use UTC times. Repeating
/// events use local ("floating") times so they stay at the same wall-clock time across daylight-saving
/// changes on the member's phone, without shipping time-zone rules.
/// </summary>
public static class IcsCalendar
{
    public static string Build(IcsEvent ev, DateTime nowUtc)
    {
        var p = ev.Pattern;
        var lines = new List<string>
        {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//Church Website//Events//EN",
            "CALSCALE:GREGORIAN",
            "METHOD:PUBLISH",
            "BEGIN:VEVENT",
            $"UID:{Escape(ev.Uid)}",
            $"DTSTAMP:{UtcStamp(nowUtc)}",
        };

        var repeats = p.Recurrence != EventRecurrence.None;
        if (p.AllDay)
        {
            var first = DateOnly.FromDateTime(p.FirstStartLocal);
            var days = Math.Max(1, (int)Math.Ceiling(p.DurationMinutes / 1440.0));
            lines.Add($"DTSTART;VALUE=DATE:{Date(first)}");
            lines.Add($"DTEND;VALUE=DATE:{Date(first.AddDays(days))}");
        }
        else if (repeats)
        {
            lines.Add($"DTSTART:{Floating(p.FirstStartLocal)}");
            lines.Add($"DTEND:{Floating(p.FirstStartLocal.AddMinutes(p.DurationMinutes))}");
        }
        else
        {
            var startUtc = ChurchTime.ToUtc(p.FirstStartLocal, ev.Zone);
            lines.Add($"DTSTART:{UtcStamp(startUtc)}");
            lines.Add($"DTEND:{UtcStamp(startUtc.AddMinutes(p.DurationMinutes))}");
        }

        if (repeats)
        {
            lines.Add($"RRULE:{RRule(p)}");
        }

        lines.Add($"SUMMARY:{Escape(ev.Title)}");
        if (!string.IsNullOrWhiteSpace(ev.Description))
        {
            lines.Add($"DESCRIPTION:{Escape(ev.Description)}");
        }

        if (!string.IsNullOrWhiteSpace(ev.Location))
        {
            lines.Add($"LOCATION:{Escape(ev.Location)}");
        }

        if (!string.IsNullOrWhiteSpace(ev.Url))
        {
            lines.Add($"URL:{ev.Url}");
        }

        lines.Add("END:VEVENT");
        lines.Add("END:VCALENDAR");

        var builder = new StringBuilder();
        foreach (var line in lines)
        {
            Fold(builder, line);
        }

        return builder.ToString();
    }

    public static string RRule(EventPattern p)
    {
        var first = DateOnly.FromDateTime(p.FirstStartLocal);
        var rule = p.Recurrence switch
        {
            EventRecurrence.Weekly => "FREQ=WEEKLY",
            EventRecurrence.EveryOtherWeek => "FREQ=WEEKLY;INTERVAL=2",
            EventRecurrence.MonthlyByDate => $"FREQ=MONTHLY;BYMONTHDAY={first.Day}",
            EventRecurrence.MonthlyByWeekday => EventSchedule.WeekdayRule(first) is var (nth, day)
                ? $"FREQ=MONTHLY;BYDAY={nth}{DayCode(day)}"
                : "",
            _ => "",
        };

        if (p.RepeatUntil is { } until)
        {
            rule += p.AllDay ? $";UNTIL={Date(until)}" : $";UNTIL={Date(until)}T235959";
        }

        return rule;
    }

    /// <summary>Escapes text per RFC 5545: backslash, semicolon, comma and newlines.</summary>
    public static string Escape(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace(";", "\\;", StringComparison.Ordinal)
            .Replace(",", "\\,", StringComparison.Ordinal)
            .ReplaceLineEndings("\n")
            .Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>Lines longer than 75 octets continue on the next line after a space (RFC 5545 §3.1).</summary>
    private static void Fold(StringBuilder builder, string line)
    {
        var bytes = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            var size = rune.Utf8SequenceLength;
            if (bytes + size > 75)
            {
                builder.Append("\r\n ");
                bytes = 1;
            }

            builder.Append(rune.ToString());
            bytes += size;
        }

        builder.Append("\r\n");
    }

    private static string DayCode(DayOfWeek day) => day.ToString()[..2].ToUpperInvariant();

    private static string Date(DateOnly date) => date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static string Floating(DateTime local) => local.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

    private static string UtcStamp(DateTime utc) => utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
}
