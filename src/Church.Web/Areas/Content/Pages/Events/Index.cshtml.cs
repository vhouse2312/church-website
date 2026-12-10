using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Events;

public class IndexModel(EventQueries events, SiteSettingsService settings) : PageModel
{
    public PagedResult<EventListItem> Result { get; private set; } = new([], 1, 20, 0);

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Result = await events.AllAsync(Zone, page, 20, cancellationToken);
    }

    public string When(EventListItem e)
    {
        var local = ChurchTime.ToLocal(e.StartUtc, Zone);
        var date = local.ToString("ddd, MMM d, yyyy", ChurchTime.Culture);
        return e.AllDay ? $"{date} · all day" : $"{date} · {ChurchTime.FormatTime(local)}";
    }
}
