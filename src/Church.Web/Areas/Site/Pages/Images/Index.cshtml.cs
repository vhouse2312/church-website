using Church.Core.Imaging;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.Images;

public class IndexModel(SiteImageService images) : PageModel
{
    public IReadOnlyList<ImageSlot> Slots { get; } = ImageSlots.All.Where(s => s.SiteWide).ToList();

    public SlotImageMap Images { get; private set; } = new(new Dictionary<string, SiteImageInfo>());

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Images = await images.GetMapAsync(cancellationToken);
}
