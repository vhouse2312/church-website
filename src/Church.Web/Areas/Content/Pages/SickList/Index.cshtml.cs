using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.SickList;

public class IndexModel(SickListService sickList, SiteSettingsService settings, TimeProvider clock) : PageModel
{
    public PagedResult<SickListRow> Result { get; private set; } = new([], 1, 25, 0);

    public bool ShowRemoved { get; private set; }

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(bool removed = false, int page = 1, CancellationToken cancellationToken = default)
    {
        var site = await settings.GetAsync(cancellationToken);
        Today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        ShowRemoved = removed;
        Result = await sickList.ForLeadersAsync(!removed, page, 25, cancellationToken);
    }
}
