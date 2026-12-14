using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Security;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Info;

/// <summary>A leader-written page at /{section}/{slug}.</summary>
public class ShowModel(PageQueries pages, IAuthorizationService authorization) : PageModel
{
    public PageDetail Item { get; private set; } = null!;

    public bool CanEdit { get; private set; }

    public string? PreviewNote { get; private set; }

    public async Task<IActionResult> OnGetAsync(string section, string slug, CancellationToken cancellationToken)
    {
        var page = await pages.GetBySlugAsync(slug.ToLowerInvariant(), cancellationToken);
        CanEdit = User.Identity?.IsAuthenticated == true && (await authorization.AuthorizeAsync(User, Permissions.ManageSite)).Succeeded;
        if (page is null || (page.IsDraft && !CanEdit))
        {
            return NotFound();
        }

        if (page.Visibility == ContentVisibility.Members && !(await authorization.ViewerAsync(User)).IsMember && !CanEdit)
        {
            return User.Identity?.IsAuthenticated == true ? NotFound() : Challenge();
        }

        // One address per page: a moved page (or different capitals) redirects to its current address.
        var canonical = page.Url;
        if (!string.Equals(Request.Path.Value, canonical, StringComparison.Ordinal))
        {
            return RedirectPermanent(canonical);
        }

        Item = page;
        PreviewNote = page.IsDraft ? "This page is a draft. Only leaders can see it." : null;
        return Page();
    }
}
