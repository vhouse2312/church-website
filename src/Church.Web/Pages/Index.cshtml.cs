using Church.Core;
using Church.Core.Content;
using Church.Core.Imaging;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages;

public class IndexModel(
    SiteSettingsService settings,
    SiteImageService images,
    ScriptureQueries scripture,
    ProgramService programs,
    GalleryService gallery,
    HistoryService history,
    AttendanceService attendance,
    EventQueries events,
    NewsQueries news,
    IAuthorizationService authorization,
    TimeProvider clock) : PageModel
{
    public SiteSettings Site { get; private set; } = new();

    public IReadOnlyList<string> ServiceTimes { get; private set; } = [];

    public string? MapUrl { get; private set; }

    public string? TelUrl { get; private set; }

    /// <summary>schema.org Church data for search engines (already JSON-escaped for a script block).</summary>
    public string StructuredData { get; private set; } = "{}";

    public SlotImageMap Images { get; private set; } = new(new Dictionary<string, SiteImageInfo>());

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public DateOnly Today { get; private set; }

    public VerseOfThePeriod? Verse { get; private set; }

    public IReadOnlyList<EventOccurrence>? Upcoming { get; private set; }

    public IReadOnlyList<NewsCard>? News { get; private set; }

    /// <summary>The current published weekly program, if any (linked from the service times card).</summary>
    public ProgramDetail? Program { get; private set; }

    /// <summary>Photo gallery under the pastor section (first 4 shown, the rest behind "Show more").</summary>
    public IReadOnlyList<GalleryCard> Gallery { get; private set; } = [];

    /// <summary>Our story section; hidden when no history has been entered.</summary>
    public ChurchStory? Story { get; private set; }

    /// <summary>Most recent attendance (Site settings switch "Show last Sunday's attendance"); null when off or none.</summary>
    public AttendanceDay? LastAttendance { get; private set; }

    /// <summary>Leaders see a hint where sample text stands in for missing content.</summary>
    public bool CanManageSite { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
        Images = await images.GetMapAsync(cancellationToken);
        Zone = ChurchTime.Resolve(Site.TimeZoneId);
        Today = ChurchTime.Today(clock, Zone);
        Program = await programs.CurrentAsync(Today, cancellationToken);
        Gallery = await gallery.ListAsync(cancellationToken);
        var story = await history.StoryAsync(cancellationToken);
        Story = story.HasContent ? story : null;
        if (Site.ShowLastSundayAttendance)
        {
            // An old count would look stale on the front page: only the last two weeks show.
            var latest = await attendance.LatestAsync(Today, cancellationToken);
            if (latest is not null && latest.Date >= Today.AddDays(-14))
            {
                // Same order as the services in Site settings (usually the order they happen in).
                var order = Attendance.Services(Site.AttendanceServices).ToList();
                int Rank(string name) => order.IndexOf(name) is var i and >= 0 ? i : int.MaxValue;
                LastAttendance = latest with { Services = [.. latest.Services.OrderBy(s => Rank(s.ServiceName))] };
            }
        }

        CanManageSite = (await authorization.AuthorizeAsync(User, Church.Core.Security.Permissions.ManageSite)).Succeeded;
        ServiceTimes = (Site.ServiceTimes ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        MapUrl = SiteLinks.MapUrl(Site);
        TelUrl = SiteLinks.TelUrl(Site);
        StructuredData = BuildStructuredData();

        var viewer = await authorization.ViewerAsync(User);
        if (Site.ShowScriptureOnHome)
        {
            Verse = await scripture.CurrentAsync(Today, Site.ScriptureMode, cancellationToken);
        }

        if (Site.ShowEventsOnHome)
        {
            var nowLocal = ChurchTime.ToLocal(clock.GetUtcNow().UtcDateTime, Zone);
            Upcoming = (await events.OccurrencesAsync(Today, Today.AddDays(14), Zone, viewer.IsMember, cancellationToken))
                .Where(o => o.AllDay ? o.Date >= Today : o.EndLocal > nowLocal)
                .Take(4)
                .ToList();
        }

        if (Site.ShowNewsOnHome)
        {
            News = await news.LatestAsync(viewer.IsMember, 3, cancellationToken);
        }
    }

    private string BuildStructuredData()
    {
        var baseUrl = Endpoints.BaseUrl(HttpContext);
        string? Absolute(ImageSlot slot) => Images.Has(slot) ? baseUrl + Images.Url(slot) : null;
        var sameAs = new[] { Site.FacebookUrl, Site.InstagramUrl, Site.YouTubeUrl }.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!.Trim()).ToList();
        return SeoMarkup.ChurchJsonLd(new ChurchFacts(
            Site.ChurchName, baseUrl + "/", Site.SeoDescription ?? Site.Tagline, Site.Phone, Site.Email,
            Site.AddressLine1, Site.City, Site.State, Site.PostalCode,
            Absolute(ImageSlots.Logo), Absolute(ImageSlots.SocialShare), sameAs, Site.FoundedYear));
    }

    public string WhenLabel(EventOccurrence o)
    {
        var day = o.Date == Today ? "Today" : o.Date == Today.AddDays(1) ? "Tomorrow" : o.StartLocal.ToString("ddd, MMM d", ChurchTime.Culture);
        return o.AllDay ? day : $"{day} · {ChurchTime.FormatTime(o.StartLocal)}";
    }
}
