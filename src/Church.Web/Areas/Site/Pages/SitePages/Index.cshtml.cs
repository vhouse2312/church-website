using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.SitePages;

public class IndexModel(PageQueries pages, SiteSettingsService settings) : PageModel
{
    public IReadOnlyList<PageListItem> Pages { get; private set; } = [];

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Pages = await pages.AllAsync(cancellationToken);
    }
}
