using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.Gallery;

/// <summary>Leaders' view of the photo gallery, in display order.</summary>
public class IndexModel(GalleryService gallery) : PageModel
{
    public IReadOnlyList<GalleryCard> Photos { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Photos = await gallery.ListAsync(cancellationToken);
}
