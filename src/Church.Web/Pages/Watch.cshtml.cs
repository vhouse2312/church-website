using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages;

/// <summary>Online services. Shows a placeholder until the YouTube feed is connected.</summary>
public class WatchModel(SiteSettingsService settings, SiteImageService images) : PageModel
{
    public SiteSettings Site { get; private set; } = new();

    public SlotImageMap Images { get; private set; } = new(new Dictionary<string, SiteImageInfo>());

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
        Images = await images.GetMapAsync(cancellationToken);
    }
}
