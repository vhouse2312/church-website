using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Security;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Church.Web.Areas.Members.Pages.Finance;

/// <summary>The monthly financial report for members: published months only (Finance can preview drafts).</summary>
public class IndexModel(FinanceReportService reports, SiteSettingsService settings, IAuthorizationService authorization) : PageModel
{
    /// <summary>"yyyy-MM"; empty = latest published month.</summary>
    [BindProperty(SupportsGet = true, Name = "month")]
    public string? Month { get; set; }

    public FinanceReport? Report { get; private set; }

    public IReadOnlyList<DateOnly> Published { get; private set; } = [];

    public IReadOnlyList<SelectListItem> MonthOptions { get; private set; } = [];

    public bool CanManage { get; private set; }

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public ChartData? CashChart { get; private set; }

    public ChartData? IncomeExpenseChart { get; private set; }

    public ChartData? ExpenseChart { get; private set; }

    public ChartData? BudgetChart { get; private set; }

    /// <summary>The month asked for when it has no published report.</summary>
    public DateOnly? MissingMonth { get; private set; }

    public DateOnly? Previous { get; private set; }

    public DateOnly? Next { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        CanManage = (await authorization.AuthorizeAsync(User, Permissions.ManageFinancialDisclosure)).Succeeded;
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Published = await reports.PublishedMonthsAsync(cancellationToken);
        var wanted = FinanceRules.ParseMonthKey(Month);
        Report = await reports.ReportAsync(wanted, includeDraft: CanManage, cancellationToken);
        if (Report is null && wanted is not null)
        {
            // A month that isn't published (or a mistyped link): show the latest one instead.
            MissingMonth = wanted;
            Report = await reports.ReportAsync(null, includeDraft: false, cancellationToken);
        }

        if (Report is null)
        {
            return;
        }

        var current = Report.Month;
        MonthOptions = Published.Select(m => new SelectListItem(FinanceRules.MonthName(m), FinanceRules.MonthKey(m), m == current)).ToList();
        Previous = Published.Where(m => m < current).Cast<DateOnly?>().FirstOrDefault();
        Next = Published.Where(m => m > current).Cast<DateOnly?>().LastOrDefault();
        BuildCharts(Report);
    }

    public static string Money(decimal value) => FinanceRules.Money(value);

    public string RevisedOn(DateTime utc) => ChurchTime.FormatLongDate(DateOnly.FromDateTime(ChurchTime.ToLocal(utc, Zone)));

    private void BuildCharts(FinanceReport report)
    {
        var trend = report.Trend;
        var labels = trend.Select(t => t.Month.ToString("MMM yy", FinanceRules.Culture)).ToList();
        if (trend.Any(t => t.Cash is not null))
        {
            CashChart = new ChartData("line", labels, [new ChartSeries("Cash in the bank", trend.Select(t => t.Cash).ToList())], "Month-end balance", Format: "currency");
        }

        if (trend.Any(t => t.Income is not null))
        {
            IncomeExpenseChart = new ChartData(
                "bar",
                labels,
                [new ChartSeries("Income", trend.Select(t => t.Income).ToList()), new ChartSeries("Expenses", trend.Select(t => t.Expenses).ToList())],
                "Amount",
                Format: "currency");
        }

        var expenses = report.Lines.Where(l => l.Kind == FinanceKind.Expense && l.Actual != 0).OrderByDescending(l => l.Actual).ToList();
        if (expenses.Count > 0)
        {
            ExpenseChart = new ChartData(
                "bar",
                expenses.Select(l => l.Name).ToList(),
                [new ChartSeries("Spent", expenses.Select(l => (decimal?)l.Actual).ToList())],
                "Spent this month",
                Horizontal: true,
                Format: "currency");
        }

        var budgeted = report.Lines.Where(l => l.Kind == FinanceKind.Expense && l.Budget is not null).ToList();
        if (budgeted.Count > 0)
        {
            BudgetChart = new ChartData(
                "bar",
                budgeted.Select(l => l.Name).ToList(),
                [new ChartSeries("Spent", budgeted.Select(l => (decimal?)l.Actual).ToList()), new ChartSeries("Budget", budgeted.Select(l => l.Budget).ToList())],
                "Amount",
                Horizontal: true,
                Format: "currency");
        }
    }
}
