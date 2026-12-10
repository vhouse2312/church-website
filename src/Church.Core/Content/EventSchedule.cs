using System.Globalization;
using Church.Core.Entities;

namespace Church.Core.Content;

/// <summary>An event's repeat rule, in church-local wall time.</summary>
public sealed record EventPattern(
    DateTime FirstStartLocal,
    int DurationMinutes,
    bool AllDay,
    EventRecurrence Recurrence,
    DateOnly? RepeatUntil);

/// <summary>
/// Expands repeating events into dates. Repeats are computed on local dates and wall-clock times, so a
/// Sunday 11:00 AM service stays at 11:00 AM across daylight-saving changes.
/// </summary>
public static class EventSchedule
{
    /// <summary>Local start times of occurrences whose date is in [from, toExclusive).</summary>
    public static IEnumerable<DateTime> StartsBetween(EventPattern pattern, DateOnly from, DateOnly toExclusive)
    {
        var first = DateOnly.FromDateTime(pattern.FirstStartLocal);
        var time = pattern.AllDay ? TimeOnly.MinValue : TimeOnly.FromDateTime(pattern.FirstStartLocal);
        var last = pattern.Recurrence == EventRecurrence.None ? first : pattern.RepeatUntil ?? DateOnly.MaxValue;
        if (from < first)
        {
            from = first;
        }

        if (last < DateOnly.MaxValue && toExclusive > last.AddDays(1))
        {
            toExclusive = last.AddDays(1);
        }

        if (from >= toExclusive)
        {
            yield break;
        }

        foreach (var date in Dates(pattern.Recurrence, first, from, toExclusive))
        {
            yield return date.ToDateTime(time);
        }
    }

    private static IEnumerable<DateOnly> Dates(EventRecurrence recurrence, DateOnly first, DateOnly from, DateOnly toExclusive)
    {
        switch (recurrence)
        {
            case EventRecurrence.None:
                if (first >= from && first < toExclusive)
                {
                    yield return first;
                }

                yield break;

            case EventRecurrence.Weekly:
            case EventRecurrence.EveryOtherWeek:
                var step = recurrence == EventRecurrence.Weekly ? 7 : 14;
                var offset = from.DayNumber - first.DayNumber;
                var k = (offset + step - 1) / step;
                for (var date = first.AddDays(k * step); date < toExclusive; date = date.AddDays(step))
                {
                    yield return date;
                }

                yield break;

            case EventRecurrence.MonthlyByDate:
            case EventRecurrence.MonthlyByWeekday:
                var (nth, weekday) = WeekdayRule(first);
                for (var month = new DateOnly(from.Year, from.Month, 1); month < toExclusive; month = month.AddMonths(1))
                {
                    DateOnly? date = recurrence == EventRecurrence.MonthlyByDate
                        ? DayOfMonth(month, first.Day)
                        : NthWeekday(month, nth, weekday);
                    if (date is { } d && d >= from && d < toExclusive)
                    {
                        yield return d;
                    }
                }

                yield break;
        }
    }

    /// <summary>
    /// Which weekday of the month a date is. Days 29–31 (a 5th weekday) mean "last", so the event
    /// still happens in months with only four.
    /// </summary>
    public static (int Nth, DayOfWeek Weekday) WeekdayRule(DateOnly date)
    {
        var nth = ((date.Day - 1) / 7) + 1;
        return (nth >= 5 ? -1 : nth, date.DayOfWeek);
    }

    private static DateOnly? DayOfMonth(DateOnly month, int day) =>
        day <= DateTime.DaysInMonth(month.Year, month.Month) ? new DateOnly(month.Year, month.Month, day) : null;

    private static DateOnly NthWeekday(DateOnly month, int nth, DayOfWeek weekday)
    {
        if (nth == -1)
        {
            var lastDay = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
            return lastDay.AddDays(-(((int)lastDay.DayOfWeek - (int)weekday + 7) % 7));
        }

        var firstOfMonth = new DateOnly(month.Year, month.Month, 1);
        var firstMatch = firstOfMonth.AddDays(((int)weekday - (int)firstOfMonth.DayOfWeek + 7) % 7);
        return firstMatch.AddDays((nth - 1) * 7);
    }

    /// <summary>Plain-English summary, e.g. "Every week on Sunday until Jun 1, 2027".</summary>
    public static string Describe(EventPattern pattern)
    {
        var first = DateOnly.FromDateTime(pattern.FirstStartLocal);
        var culture = ChurchTime.Culture;
        var text = pattern.Recurrence switch
        {
            EventRecurrence.Weekly => $"Every week on {first.DayOfWeek}",
            EventRecurrence.EveryOtherWeek => $"Every other week on {first.DayOfWeek}",
            EventRecurrence.MonthlyByDate => $"Every month on the {Ordinal(first.Day)}",
            EventRecurrence.MonthlyByWeekday => WeekdayRule(first) switch
            {
                (-1, var day) => $"Every month on the last {day}",
                (var n, var day) => $"Every month on the {Ordinal(n)} {day}",
            },
            _ => "",
        };

        if (text.Length > 0 && pattern.RepeatUntil is { } until)
        {
            text += $" until {until.ToString("MMM d, yyyy", culture)}";
        }

        return text;
    }

    public static string Ordinal(int n)
    {
        var suffix = (n % 100) is 11 or 12 or 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return n.ToString(CultureInfo.InvariantCulture) + suffix;
    }
}
