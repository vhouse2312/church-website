using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Giving.Pages;

/// <summary>Giving home: this year's totals by fund, the deposits, and a form to start a new deposit.</summary>
public class IndexModel(GivingService giving, SiteSettingsService settings, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "year")]
    public int? Year { get; set; }

    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    [BindProperty]
    public DateOnly? NewDate { get; set; }

    [BindProperty]
    public Guid RequestId { get; set; }

    public GivingYear Summary { get; private set; } = new(0, [], 0, 0, 0);

    public IReadOnlyList<int> Years { get; private set; } = [];

    public PagedResult<DepositRow> Deposits { get; private set; } = new([], 1, GivingService.PageSize, 0);

    public int FundCount { get; private set; }

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Today = ChurchTime.Today(clock, zone);
        Years = await giving.YearsAsync(cancellationToken);
        var year = Year is int y && Years.Contains(y) ? y : Today.Year;
        Summary = await giving.YearAsync(year, cancellationToken);
        Deposits = await giving.DepositsAsync(PageNumber, cancellationToken);
        FundCount = (await giving.FundsAsync(cancellationToken)).Count;
        NewDate = Today;
        RequestId = Guid.NewGuid();
    }

    public async Task<IActionResult> OnPostStartAsync(CancellationToken cancellationToken)
    {
        if (NewDate is not DateOnly date)
        {
            TempData["ErrorMessage"] = "Choose the deposit date.";
            return RedirectToPage();
        }

        var created = await giving.CreateDepositAsync(date, RequestId, cancellationToken);
        if (!created.Succeeded)
        {
            TempData["ErrorMessage"] = created.Error;
            return RedirectToPage();
        }

        return RedirectToPage("Deposits/Edit", new { id = created.Id });
    }
}
