using Church.Core.Content;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Info;

/// <summary>Overview of one menu (/about, /ministries, /connect) with a card per page.</summary>
public class SectionModel(PageQueries pages, SiteImageService images, IAuthorizationService authorization) : PageModel
{
    public PageSection Section { get; private set; }

    public IReadOnlyList<PageLink> Pages { get; private set; } = [];

    public SlotImageMap Images { get; private set; } = new(new Dictionary<string, SiteImageInfo>());

    public async Task<IActionResult> OnGetAsync(string section, CancellationToken cancellationToken)
    {
        if (PageAddress.ParseSection(section) is not { } parsed || parsed == PageSection.Hidden)
        {
            return NotFound();
        }

        var canonical = "/" + PageAddress.SectionPath(parsed);
        if (!string.Equals(Request.Path.Value, canonical, StringComparison.Ordinal))
        {
            return RedirectPermanent(canonical);
        }

        Section = parsed;
        var viewer = await authorization.ViewerAsync(User);
        Pages = (await pages.PublishedAsync(viewer.IsMember, cancellationToken)).Where(p => p.Section == parsed).ToList();
        Images = await images.GetMapAsync(cancellationToken);

        // Connect always has the contact and visit pages, so it is never empty.
        return Pages.Count == 0 && parsed != PageSection.Connect ? NotFound() : Page();
    }
}
