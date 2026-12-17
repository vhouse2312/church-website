using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Finance.Pages.Categories;

public class IndexModel(FinanceSetupService setup, SiteSettingsService settings, AuditService audit) : PageModel
{
    public IReadOnlyList<FinanceCategoryRow> Rows { get; private set; } = [];

    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Rows = await setup.CategoryRowsAsync(cancellationToken);
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Changes = await audit.LastChangedAsync(nameof(FinanceCategory), Rows.Select(r => (object)r.Category.Id), zone, cancellationToken);
    }

    public async Task<IActionResult> OnPostStarterAsync(CancellationToken cancellationToken)
    {
        var added = await setup.AddStarterCategoriesAsync(cancellationToken);
        TempData["StatusMessage"] = added > 0
            ? $"{added} categories were added. Rename, add or turn off lines to match your church's books."
            : "Categories already exist, so nothing was added.";
        return RedirectToPage();
    }
}
