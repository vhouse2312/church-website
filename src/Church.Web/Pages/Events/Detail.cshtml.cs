using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Events;

public class DetailModel(
    EventQueries events,
    SiteSettingsService settings,
    IAuthorizationService authorization,
    TimeProvider clock) : PageModel
{
    public ChurchEvent Event { get; private set; } = null!;

    /// <summary>The occurrence being shown (local start), or null when the event has no dates left.</summary>
    public DateTime? Start { get; private set; }

    public IReadOnlyList<DateTime> NextDates { get; private set; } = [];

    public string Schedule { get; private set; } = "";

    public string? MapUrl { get; private set; }

    public Viewer Viewer { get; private set; } = new(false, false);

    public async Task<IActionResult> OnGetAsync(int id, string? date, CancellationToken cancellationToken)
    {
        var ev = await events.GetAsync(id, cancellationToken);
        Viewer = await authorization.ViewerAsync(User);
        if (ev is null)
        {
            return NotFound();
        }

        if (ev.Visibility == ContentVisibility.Members && !Viewer.IsMember)
        {
            return User.Identity?.IsAuthenticated == true ? NotFound() : Challenge();
        }

        Event = ev;
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        var pattern = EventQueries.Pattern(ev, zone);
        var today = ChurchTime.Today(clock, zone);
        Schedule = EventSchedule.Describe(pattern);

        // The requested date if the event happens then; otherwise the next date from today; otherwise the first.
        if (ContentPages.ParseDate(date) is { } requested
            && EventSchedule.StartsBetween(pattern, requested, requested.AddDays(1)).FirstOrDefault() is { } onRequested
            && onRequested != default)
        {
            Start = onRequested;
        }

        var upcoming = EventSchedule.StartsBetween(pattern, today, today.AddYears(2)).Take(6).ToList();
        Start ??= upcoming.Count > 0 ? upcoming[0] : pattern.FirstStartLocal;
        NextDates = ev.Recurrence == EventRecurrence.None ? [] : upcoming.Where(d => d != Start).Take(5).ToList();

        if (!string.IsNullOrWhiteSpace(ev.Location))
        {
            MapUrl = $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(ev.Location)}";
        }

        return Page();
    }

    public string WhenLabel
    {
        get
        {
            if (Start is not { } start)
            {
                return "";
            }

            var date = ChurchTime.FormatLongDate(DateOnly.FromDateTime(start)) + ", " + start.Year;
            if (Event.AllDay)
            {
                var days = Math.Max(1, Event.DurationMinutes / 1440);
                return days == 1 ? $"{date} · all day"
                    : $"{date} – {ChurchTime.FormatLongDate(DateOnly.FromDateTime(start.AddDays(days - 1)))}";
            }

            return $"{date} · {ChurchTime.FormatTime(start)} – {ChurchTime.FormatTime(start.AddMinutes(Event.DurationMinutes))}";
        }
    }
}
