using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Finance.Pages.Accounts;

public class IndexModel(FinanceSetupService setup, SiteSettingsService settings, AuditService audit) : PageModel
{
    public IReadOnlyList<FinanceAccountRow> Rows { get; private set; } = [];

    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Rows = await setup.AccountRowsAsync(cancellationToken);
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Changes = await audit.LastChangedAsync(nameof(FinanceAccount), Rows.Select(r => (object)r.Account.Id), zone, cancellationToken);
    }
}
