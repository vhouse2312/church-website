using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.SitePages;

public class IndexModel(PageQueries pages, SiteSettingsService settings, AuditService audit) : PageModel
{
    /// <summary>Who last changed each item on this page (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public IReadOnlyList<PageListItem> Pages { get; private set; } = [];

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Pages = await pages.AllAsync(cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(SitePage), Pages.Select(i => (object)i.Id), Zone, cancellationToken);
    }
}
