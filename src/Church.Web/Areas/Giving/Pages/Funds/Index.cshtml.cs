using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Giving.Pages.Funds;

public class IndexModel(GivingService giving, SiteSettingsService settings, AuditService audit) : PageModel
{
    public IReadOnlyList<FundRow> Rows { get; private set; } = [];

    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Rows = await giving.FundRowsAsync(cancellationToken);
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Changes = await audit.LastChangedAsync(nameof(GivingFund), Rows.Select(r => (object)r.Fund.Id), zone, cancellationToken);
    }

    public async Task<IActionResult> OnPostStarterAsync(CancellationToken cancellationToken)
    {
        var added = await giving.AddStarterFundsAsync(cancellationToken);
        TempData["StatusMessage"] = added > 0 ? $"{added} funds were added. Rename or turn off any you don't use." : "You already have funds.";
        return RedirectToPage();
    }
}
