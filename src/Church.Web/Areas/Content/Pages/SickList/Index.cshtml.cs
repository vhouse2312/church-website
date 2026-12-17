using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.SickList;

public class IndexModel(SickListService sickList, SiteSettingsService settings, TimeProvider clock, AuditService audit) : PageModel
{
    /// <summary>Who last changed each item on this page (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public PagedResult<SickListRow> Result { get; private set; } = new([], 1, 25, 0);

    public bool ShowRemoved { get; private set; }

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(bool removed = false, int page = 1, CancellationToken cancellationToken = default)
    {
        var site = await settings.GetAsync(cancellationToken);
        Today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        ShowRemoved = removed;
        Result = await sickList.ForLeadersAsync(!removed, page, 25, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(SickListEntry), Result.Items.Select(i => (object)i.Id), ChurchTime.Resolve(site.TimeZoneId), cancellationToken);
    }
}
