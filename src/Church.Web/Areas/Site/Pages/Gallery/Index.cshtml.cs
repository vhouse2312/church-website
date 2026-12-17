using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.Gallery;

/// <summary>Leaders' view of the photo gallery, in display order.</summary>
public class IndexModel(GalleryService gallery, SiteSettingsService settings, AuditService audit) : PageModel
{
    public IReadOnlyList<GalleryCard> Photos { get; private set; } = [];

    /// <summary>Who last changed each photo (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Photos = await gallery.ListAsync(cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(GalleryPhoto), Photos.Select(p => (object)p.Id), zone, cancellationToken);
    }
}
