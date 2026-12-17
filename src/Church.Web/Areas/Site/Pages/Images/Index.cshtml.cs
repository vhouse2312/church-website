using Church.Core;
using Church.Core.Entities;
using Church.Core.Imaging;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.Images;

public class IndexModel(SiteImageService images, SiteSettingsService settings, AuditService audit) : PageModel
{
    public IReadOnlyList<ImageSlot> Slots { get; } = ImageSlots.All.Where(s => s.SiteWide).ToList();

    public SlotImageMap Images { get; private set; } = new(new Dictionary<string, SiteImageInfo>());

    /// <summary>Who last changed each uploaded image (from the audit log), keyed by image id.</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Images = await images.GetMapAsync(cancellationToken);
        var ids = Slots.Select(Images.Info).OfType<SiteImageInfo>().Select(i => (object)i.Id);
        Changes = await audit.LastChangedAsync(nameof(SiteImage), ids, zone, cancellationToken);
    }
}
