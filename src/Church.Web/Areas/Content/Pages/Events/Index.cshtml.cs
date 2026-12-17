using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Events;

public class IndexModel(EventQueries events, SiteSettingsService settings, AuditService audit) : PageModel
{
    /// <summary>Who last changed each item on this page (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public PagedResult<EventListItem> Result { get; private set; } = new([], 1, 20, 0);

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Result = await events.AllAsync(Zone, page, 20, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(ChurchEvent), Result.Items.Select(i => (object)i.Id), Zone, cancellationToken);
    }

    public string When(EventListItem e)
    {
        var local = ChurchTime.ToLocal(e.StartUtc, Zone);
        var date = local.ToString("ddd, MMM d, yyyy", ChurchTime.Culture);
        return e.AllDay ? $"{date} · all day" : $"{date} · {ChurchTime.FormatTime(local)}";
    }
}
