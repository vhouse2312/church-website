using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Giving.Pages.Statements;

/// <summary>Every statement for a year on one page, each printing on its own sheet.</summary>
public class PrintModel(GivingService giving, SiteSettingsService settings, TimeProvider clock) : PageModel
{
    public int Year { get; private set; }

    public IReadOnlyList<StatementView> Statements { get; private set; } = [];

    public async Task OnGetAsync(int year, CancellationToken cancellationToken)
    {
        Year = year;
        var site = await settings.GetAsync(cancellationToken);
        var today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        Statements = (await giving.StatementsAsync(year, null, cancellationToken))
            .Select(s => new StatementView(s, site, today)).ToList();
    }
}
