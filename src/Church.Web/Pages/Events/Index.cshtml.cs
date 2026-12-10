using Church.Core;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Events;

/// <summary>Two weeks of events: an agenda list on phones, a 2 × 7 grid on larger screens.</summary>
public class IndexModel(
    EventQueries events,
    SiteSettingsService settings,
    IAuthorizationService authorization,
    TimeProvider clock) : PageModel
{
    public const int Days = 14;

    public DateOnly Start { get; private set; }

    public DateOnly Today { get; private set; }

    public ILookup<DateOnly, EventOccurrence> ByDate { get; private set; } = Array.Empty<EventOccurrence>().ToLookup(o => o.Date);

    public Viewer Viewer { get; private set; } = new(false, false);

    public IEnumerable<DateOnly> Dates => Enumerable.Range(0, Days).Select(Start.AddDays);

    public async Task OnGetAsync(string? start, CancellationToken cancellationToken)
    {
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Today = ChurchTime.Today(clock, zone);
        var requested = ContentPages.ParseDate(start) ?? Today;
        Start = requested.AddDays(-(int)requested.DayOfWeek); // weeks start on Sunday
        Viewer = await authorization.ViewerAsync(User);
        var occurrences = await events.OccurrencesAsync(Start, Start.AddDays(Days), zone, Viewer.IsMember, cancellationToken);
        ByDate = occurrences.ToLookup(o => o.Date);
    }

    public string RangeLabel =>
        Start.Year == Start.AddDays(Days - 1).Year
            ? $"{Start.ToString("MMM d", ChurchTime.Culture)} – {Start.AddDays(Days - 1).ToString("MMM d, yyyy", ChurchTime.Culture)}"
            : $"{Start.ToString("MMM d, yyyy", ChurchTime.Culture)} – {Start.AddDays(Days - 1).ToString("MMM d, yyyy", ChurchTime.Culture)}";

    public static string TimeLabel(EventOccurrence o) =>
        o.AllDay ? "All day" : ChurchTime.FormatTime(o.StartLocal);
}
