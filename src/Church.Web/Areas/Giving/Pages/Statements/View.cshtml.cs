using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Giving.Pages.Statements;

/// <summary>What the statement partial needs.</summary>
public sealed record StatementView(GiverStatement Statement, SiteSettings Site, DateOnly PrintedOn);

/// <summary>One giver's statement for a year.</summary>
public class ViewModel(GivingService giving, SiteSettingsService settings, TimeProvider clock) : PageModel
{
    public StatementView? Statement { get; private set; }

    public int Year { get; private set; }

    public async Task<IActionResult> OnGetAsync(int year, int giverId, CancellationToken cancellationToken)
    {
        Year = year;
        var statement = (await giving.StatementsAsync(year, giverId, cancellationToken)).FirstOrDefault();
        if (statement is null)
        {
            if (await giving.GetGiverAsync(giverId, cancellationToken) is null)
            {
                return NotFound();
            }

            return Page();
        }

        var site = await settings.GetAsync(cancellationToken);
        Statement = new StatementView(statement, site, ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId)));
        return Page();
    }
}
