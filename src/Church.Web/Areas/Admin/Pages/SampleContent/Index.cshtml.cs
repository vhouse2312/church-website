using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Admin.Pages.SampleContent;

/// <summary>Administrators load placeholder content to show the whole site, and remove it before going live.</summary>
public class IndexModel(SampleContentService samples, PageQueries pages) : PageModel
{
    public SampleContentStatus Status { get; private set; } = new(new Dictionary<string, int>());

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Status = await samples.StatusAsync(cancellationToken);

    public async Task<IActionResult> OnPostLoadAsync(CancellationToken cancellationToken)
    {
        var before = await samples.StatusAsync(cancellationToken);
        if (before.IsLoaded)
        {
            TempData["StatusMessage"] = "Sample content is already loaded.";
            return RedirectToPage();
        }

        var after = await samples.LoadAsync(cancellationToken);
        pages.Invalidate(); // sample pages and Our story appear in the menu right away
        TempData["StatusMessage"] = $"Added {after.Total} sample records. Look around the site, then remove them here before going live.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveAsync(CancellationToken cancellationToken)
    {
        var result = await samples.RemoveAsync(cancellationToken);
        pages.Invalidate();
        if (result.Kept > 0)
        {
            TempData["ErrorMessage"] = $"Removed {result.Removed} sample records. {result.Kept} were kept because real finance months use them; remove those months first, then try again.";
        }
        else
        {
            TempData["StatusMessage"] = $"Removed {result.Removed} sample records. Only your own content is left.";
        }

        return RedirectToPage();
    }
}
