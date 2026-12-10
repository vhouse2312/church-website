using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Imaging;
using SkiaSharp;

namespace Church.Tests;

public class EventScheduleTests
{
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    private static List<DateTime> Starts(EventPattern p, DateOnly from, DateOnly to) => EventSchedule.StartsBetween(p, from, to).ToList();

    [Fact]
    public void One_time_event_appears_only_on_its_date()
    {
        var p = new EventPattern(new DateTime(2026, 3, 8, 11, 0, 0), 90, false, EventRecurrence.None, null);

        Assert.Equal([new DateTime(2026, 3, 8, 11, 0, 0)], Starts(p, D(2026, 3, 1), D(2026, 3, 15)));
        Assert.Empty(Starts(p, D(2026, 3, 9), D(2026, 3, 30)));
    }

    [Fact]
    public void Weekly_event_keeps_wall_clock_time_across_daylight_saving()
    {
        // US clocks spring forward on Sunday, March 8, 2026.
        var zone = ChurchTime.Resolve("America/New_York");
        var p = new EventPattern(new DateTime(2026, 3, 1, 11, 0, 0), 60, false, EventRecurrence.Weekly, null);

        var starts = Starts(p, D(2026, 3, 1), D(2026, 3, 16));

        Assert.Equal([D(2026, 3, 1), D(2026, 3, 8), D(2026, 3, 15)], starts.Select(DateOnly.FromDateTime));
        Assert.All(starts, s => Assert.Equal(new TimeOnly(11, 0), TimeOnly.FromDateTime(s)));
        Assert.Equal(16, ChurchTime.ToUtc(starts[0], zone).Hour); // EST, UTC-5
        Assert.Equal(15, ChurchTime.ToUtc(starts[1], zone).Hour); // EDT, UTC-4
    }

    [Fact]
    public void Weekly_event_starting_mid_range_is_not_shown_before_its_first_date()
    {
        var p = new EventPattern(new DateTime(2026, 3, 11, 19, 0, 0), 60, false, EventRecurrence.Weekly, null);

        Assert.Equal([D(2026, 3, 11), D(2026, 3, 18)], Starts(p, D(2026, 3, 1), D(2026, 3, 22)).Select(DateOnly.FromDateTime));
    }

    [Fact]
    public void Every_other_week_skips_alternate_weeks_from_the_first_date()
    {
        var p = new EventPattern(new DateTime(2026, 1, 4, 9, 0, 0), 60, false, EventRecurrence.EveryOtherWeek, null);

        Assert.Equal([D(2026, 3, 1), D(2026, 3, 15), D(2026, 3, 29)], Starts(p, D(2026, 2, 23), D(2026, 4, 5)).Select(DateOnly.FromDateTime));
    }

    [Fact]
    public void Monthly_by_date_skips_months_without_that_day()
    {
        var p = new EventPattern(new DateTime(2026, 1, 31, 10, 0, 0), 60, false, EventRecurrence.MonthlyByDate, null);

        Assert.Equal([D(2026, 1, 31), D(2026, 3, 31)], Starts(p, D(2026, 1, 1), D(2026, 4, 30)).Select(DateOnly.FromDateTime));
    }

    [Fact]
    public void Monthly_by_weekday_uses_the_same_numbered_weekday()
    {
        // March 10, 2026 is the 2nd Tuesday.
        var p = new EventPattern(new DateTime(2026, 3, 10, 18, 30, 0), 60, false, EventRecurrence.MonthlyByWeekday, null);

        Assert.Equal([D(2026, 3, 10), D(2026, 4, 14), D(2026, 5, 12)], Starts(p, D(2026, 3, 1), D(2026, 6, 1)).Select(DateOnly.FromDateTime));
        Assert.Equal("Every month on the 2nd Tuesday", EventSchedule.Describe(p));
    }

    [Fact]
    public void Fifth_weekday_means_last_weekday_so_short_months_still_have_it()
    {
        // March 29, 2026 is the 5th (last) Sunday; April has only four Sundays.
        var p = new EventPattern(new DateTime(2026, 3, 29, 15, 0, 0), 60, false, EventRecurrence.MonthlyByWeekday, null);

        Assert.Equal([D(2026, 3, 29), D(2026, 4, 26)], Starts(p, D(2026, 3, 1), D(2026, 5, 1)).Select(DateOnly.FromDateTime));
        Assert.Equal("Every month on the last Sunday", EventSchedule.Describe(p));
    }

    [Fact]
    public void Repeat_until_is_inclusive()
    {
        var p = new EventPattern(new DateTime(2026, 3, 1, 11, 0, 0), 60, false, EventRecurrence.Weekly, D(2026, 3, 15));

        Assert.Equal([D(2026, 3, 1), D(2026, 3, 8), D(2026, 3, 15)], Starts(p, D(2026, 3, 1), D(2026, 4, 30)).Select(DateOnly.FromDateTime));
        Assert.Equal("Every week on Sunday until Mar 15, 2026", EventSchedule.Describe(p));
    }

    [Fact]
    public void Time_in_the_spring_forward_gap_moves_forward()
    {
        var zone = ChurchTime.Resolve("America/New_York");

        var utc = ChurchTime.ToUtc(new DateTime(2026, 3, 8, 2, 30, 0), zone);

        Assert.Equal(new DateTime(2026, 3, 8, 7, 30, 0), utc); // 3:30 AM EDT
    }
}

public class IcsCalendarTests
{
    private static readonly TimeZoneInfo Zone = ChurchTime.Resolve("America/New_York");

    private static string Build(EventPattern p, string title = "Bible Study", string? description = null) =>
        IcsCalendar.Build(new IcsEvent("event-1@example.org", title, description, "Fellowship Hall", null, p, Zone), new DateTime(2026, 3, 1, 12, 0, 0));

    [Fact]
    public void One_time_event_uses_utc_times()
    {
        var ics = Build(new EventPattern(new DateTime(2026, 3, 11, 19, 0, 0), 90, false, EventRecurrence.None, null));

        Assert.Contains("DTSTART:20260311T230000Z\r\n", ics);
        Assert.Contains("DTEND:20260312T003000Z\r\n", ics);
        Assert.DoesNotContain("RRULE", ics);
        Assert.StartsWith("BEGIN:VCALENDAR\r\n", ics);
    }

    [Fact]
    public void Repeating_event_uses_local_times_and_a_rule()
    {
        var ics = Build(new EventPattern(new DateTime(2026, 3, 10, 18, 30, 0), 60, false, EventRecurrence.MonthlyByWeekday, new DateOnly(2026, 12, 31)));

        Assert.Contains("DTSTART:20260310T183000\r\n", ics);
        Assert.Contains("RRULE:FREQ=MONTHLY;BYDAY=2TU;UNTIL=20261231T235959\r\n", ics);
    }

    [Theory]
    [InlineData(EventRecurrence.Weekly, "FREQ=WEEKLY")]
    [InlineData(EventRecurrence.EveryOtherWeek, "FREQ=WEEKLY;INTERVAL=2")]
    [InlineData(EventRecurrence.MonthlyByDate, "FREQ=MONTHLY;BYMONTHDAY=29")]
    [InlineData(EventRecurrence.MonthlyByWeekday, "FREQ=MONTHLY;BYDAY=-1SU")]
    public void Rules(EventRecurrence recurrence, string expected) =>
        Assert.Equal(expected, IcsCalendar.RRule(new EventPattern(new DateTime(2026, 3, 29, 15, 0, 0), 60, false, recurrence, null)));

    [Fact]
    public void All_day_events_use_dates()
    {
        var ics = Build(new EventPattern(new DateTime(2026, 7, 13, 0, 0, 0), 3 * 1440, true, EventRecurrence.None, null));

        Assert.Contains("DTSTART;VALUE=DATE:20260713\r\n", ics);
        Assert.Contains("DTEND;VALUE=DATE:20260716\r\n", ics);
    }

    [Fact]
    public void Text_is_escaped_and_long_lines_are_folded()
    {
        var ics = Build(
            new EventPattern(new DateTime(2026, 3, 11, 19, 0, 0), 60, false, EventRecurrence.None, null),
            title: "Potluck; bring a dish, please",
            description: new string('é', 60) + "\nSecond line");

        Assert.Contains("SUMMARY:Potluck\\; bring a dish\\, please\r\n", ics);
        Assert.All(ics.Split("\r\n"), line => Assert.True(System.Text.Encoding.UTF8.GetByteCount(line) <= 75, line));
        Assert.Contains("\\nSecond line", ics.Replace("\r\n ", "", StringComparison.Ordinal));
    }
}

public class TextFormatterTests
{
    [Fact]
    public void Blank_lines_split_paragraphs_and_single_newlines_split_lines()
    {
        var paragraphs = TextFormatter.Format("First line\nsecond line\r\n\r\n  \nNext paragraph");

        Assert.Equal(2, paragraphs.Count);
        Assert.Equal(2, paragraphs[0].Count);
        Assert.Equal("Next paragraph", paragraphs[1][0][0].Text);
    }

    [Fact]
    public void Web_addresses_become_links_without_trailing_punctuation()
    {
        var segments = TextFormatter.Linkify("Sign up at https://example.org/form. Or visit www.example.org!");

        Assert.Equal(["Sign up at ", "https://example.org/form", ". Or visit ", "www.example.org", "!"], segments.Select(s => s.Text));
        Assert.Equal("https://example.org/form", segments[1].Url);
        Assert.Equal("https://www.example.org", segments[3].Url);
    }

    [Fact]
    public void Markup_stays_plain_text()
    {
        var segments = TextFormatter.Linkify("<script>alert(1)</script> javascript:alert(1)");

        Assert.All(segments, s => Assert.Null(s.Url));
    }

    [Fact]
    public void Excerpt_uses_the_first_paragraph_and_cuts_at_a_word()
    {
        Assert.Equal("Short.", TextFormatter.Excerpt("Short.\n\nMore"));
        var excerpt = TextFormatter.Excerpt(string.Join(' ', Enumerable.Repeat("word", 80)), 50);
        Assert.EndsWith("word…", excerpt);
        Assert.True(excerpt.Length <= 51);
    }
}

public class ScriptureRotationTests
{
    [Fact]
    public void Weekly_verse_is_the_same_all_week_and_changes_on_sunday()
    {
        var sunday = new DateOnly(2026, 3, 8);
        var week = Enumerable.Range(0, 7).Select(i => ScriptureRotation.Pick(sunday.AddDays(i), ScriptureMode.Weekly)).Distinct().ToList();

        Assert.Single(week);
        Assert.NotEqual(week[0], ScriptureRotation.Pick(sunday.AddDays(7), ScriptureMode.Weekly));
        Assert.Equal(sunday, ScriptureRotation.PeriodStart(new DateOnly(2026, 3, 14), ScriptureMode.Weekly));
    }

    [Fact]
    public void Daily_verse_changes_every_day()
    {
        var day = new DateOnly(2026, 3, 8);

        Assert.NotEqual(ScriptureRotation.Pick(day, ScriptureMode.Daily), ScriptureRotation.Pick(day.AddDays(1), ScriptureMode.Daily));
    }

    [Fact]
    public void Built_in_list_covers_a_year_of_weeks_without_repeats()
    {
        Assert.True(ScriptureRotation.Verses.Count >= 52);
        Assert.Equal(ScriptureRotation.Verses.Count, ScriptureRotation.Verses.Select(v => v.Reference).Distinct().Count());
        Assert.All(ScriptureRotation.Verses, v => Assert.False(string.IsNullOrWhiteSpace(v.Text)));
    }
}

public class SlotImageProcessorTests
{
    private static byte[] MakePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.SteelBlue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public void Cover_slots_are_cropped_to_exact_size()
    {
        var result = SlotImageProcessor.Process(MakePng(2400, 2400), ImageSlots.Card);

        Assert.Null(result.Error);
        using var output = SKBitmap.Decode(result.Webp);
        Assert.Equal((1200, 675), (output.Width, output.Height));
    }

    [Fact]
    public void Contain_slots_keep_the_whole_image()
    {
        var result = SlotImageProcessor.Process(MakePng(300, 300), ImageSlots.Logo);

        Assert.Null(result.Error);
        using var output = SKBitmap.Decode(result.Webp);
        Assert.Equal((400, 120), (output.Width, output.Height));
        Assert.Equal(0, output.GetPixel(0, 0).Alpha); // transparent padding at the sides
    }

    [Fact]
    public void Too_small_images_are_rejected_with_the_needed_size()
    {
        var result = SlotImageProcessor.Process(MakePng(1000, 600), ImageSlots.Card);

        Assert.Null(result.Webp);
        Assert.Contains("1200 × 675", result.Error);
    }

    [Fact]
    public void Non_images_are_rejected() =>
        Assert.NotNull(SlotImageProcessor.Process("GIF89a not allowed"u8.ToArray(), ImageSlots.Card).Error);
}
