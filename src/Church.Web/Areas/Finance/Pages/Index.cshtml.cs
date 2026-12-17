using System.Globalization;
using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Finance.Pages;

public class IndexModel(
    FinanceMonthService months,
    FinanceSetupService setup,
    SiteSettingsService settings,
    AuditService audit,
    TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    /// <summary>"yyyy-MM" from the month picker.</summary>
    [BindProperty]
    public string? StartMonth { get; set; }

    [BindProperty]
    public Guid RequestId { get; set; }

    public PagedResult<FinanceMonthRow> Result { get; private set; } = new([], 1, FinanceMonthService.PageSize, 0);

    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public int CategoryCount { get; private set; }

    public int AccountCount { get; private set; }

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        RequestId = Guid.NewGuid();
        // Usually the month just ended.
        StartMonth = FinanceRules.MonthKey(FinanceRules.MonthOf(ChurchTime.Today(clock, Zone)).AddMonths(-1));
    }

    public async Task<IActionResult> OnPostStartAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        if (FinanceRules.ParseMonthKey(StartMonth) is not { } month)
        {
            ModelState.AddModelError(nameof(StartMonth), "Choose a month.");
            return Page();
        }

        if (month > FinanceRules.MonthOf(ChurchTime.Today(clock, Zone)))
        {
            ModelState.AddModelError(nameof(StartMonth), "That month hasn't started yet.");
            return Page();
        }

        var created = await months.CreateAsync(month, RequestId, cancellationToken);
        if (!created.Succeeded)
        {
            ModelState.AddModelError(nameof(StartMonth), created.Error!);
            if (await months.FindAsync(month, cancellationToken) is int existing)
            {
                return RedirectToPage("Months/Edit", new { id = existing });
            }

            return Page();
        }

        TempData["StatusMessage"] = created.AlreadyExisted ? null : $"{FinanceRules.MonthName(month)} was started as a draft. Members won't see it until you publish it.";
        return RedirectToPage("Months/Edit", new { id = created.Id });
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Result = await months.ListAsync(PageNumber, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(FinanceMonth), Result.Items.Select(m => (object)m.Id), Zone, cancellationToken);
        CategoryCount = (await setup.CategoriesAsync(cancellationToken)).Count;
        AccountCount = (await setup.AccountsAsync(cancellationToken)).Count;
        if (RequestId == Guid.Empty)
        {
            RequestId = Guid.NewGuid();
        }
    }

    public static string Revised(DateTime utc, TimeZoneInfo zone) =>
        ChurchTime.ToLocal(utc, zone).ToString("MMM d, yyyy", CultureInfo.GetCultureInfo("en-US"));
}
