using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record FinanceBalanceLine(string Account, decimal Balance);

/// <summary>Totals for one month of the trend charts; null when that month isn't published.</summary>
public sealed record FinanceTrendPoint(DateOnly Month, decimal? Income, decimal? Expenses, decimal? Cash);

public sealed record FinanceReport(
    int Id,
    DateOnly Month,
    bool IsPublished,
    DateTime? RevisedUtc,
    string? Note,
    IReadOnlyList<FinanceLine> Lines,
    IReadOnlyList<FinanceBalanceLine> Balances,
    decimal YearIncome,
    decimal YearExpenses,
    IReadOnlyList<FinanceTrendPoint> Trend)
{
    public decimal Income => FinanceRules.Total(Lines, FinanceKind.Income);

    public decimal Expenses => FinanceRules.Total(Lines, FinanceKind.Expense);

    public decimal Net => Income - Expenses;

    public decimal? IncomeBudget => FinanceRules.BudgetTotal(Lines, FinanceKind.Income);

    public decimal? ExpenseBudget => FinanceRules.BudgetTotal(Lines, FinanceKind.Expense);

    public decimal? Cash => Balances.Count == 0 ? null : Balances.Sum(b => b.Balance);
}

/// <summary>The members' monthly report: published months only (Finance can preview a draft).</summary>
public sealed class FinanceReportService(ChurchDbContext db)
{
    public const int TrendMonths = 12;

    public async Task<IReadOnlyList<DateOnly>> PublishedMonthsAsync(CancellationToken cancellationToken) =>
        await db.FinanceMonths.AsNoTracking().Where(m => m.IsPublished).OrderByDescending(m => m.Month)
            .Select(m => m.Month).ToListAsync(cancellationToken);

    /// <summary>The report for <paramref name="month"/> (latest published when null), or null if there is none to show.</summary>
    public async Task<FinanceReport?> ReportAsync(DateOnly? month, bool includeDraft, CancellationToken cancellationToken)
    {
        var months = db.FinanceMonths.AsNoTracking().Where(m => m.IsPublished || includeDraft);
        var row = month is { } wanted
            ? await months.SingleOrDefaultAsync(m => m.Month == wanted, cancellationToken)
            : await db.FinanceMonths.AsNoTracking().Where(m => m.IsPublished).OrderByDescending(m => m.Month).FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            return null;
        }

        var categories = await db.FinanceCategories.AsNoTracking()
            .Select(c => new FinanceCategoryInfo(c.Id, c.ParentId, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(cancellationToken);
        var kinds = categories.ToDictionary(c => c.Id, c => c.Kind);

        var first = row.Month.AddMonths(-(TrendMonths - 1));
        var yearStart = new DateOnly(row.Month.Year, 1, 1);
        var from = first < yearStart ? first : yearStart;
        var rangeMonths = await db.FinanceMonths.AsNoTracking()
            .Where(m => m.Month >= from && m.Month <= row.Month && (m.IsPublished || m.Id == row.Id))
            .Select(m => new { m.Id, m.Month })
            .ToListAsync(cancellationToken);
        var ids = rangeMonths.Select(m => m.Id).ToList();
        var entries = await db.FinanceEntries.AsNoTracking().Where(e => ids.Contains(e.FinanceMonthId))
            .Select(e => new { e.FinanceMonthId, e.CategoryId, e.Actual, e.Budget })
            .ToListAsync(cancellationToken);
        var balances = await db.FinanceBalances.AsNoTracking().Where(b => ids.Contains(b.FinanceMonthId))
            .Select(b => new { b.FinanceMonthId, b.AccountId, b.Balance })
            .ToListAsync(cancellationToken);
        var accounts = await db.FinanceAccounts.AsNoTracking()
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Name)
            .Select(a => new { a.Id, a.Name })
            .ToListAsync(cancellationToken);

        decimal Sum(int monthId, FinanceKind kind) =>
            entries.Where(e => e.FinanceMonthId == monthId && kinds.GetValueOrDefault(e.CategoryId) == kind).Sum(e => e.Actual ?? 0);

        var lines = FinanceRules.Build(categories, entries.Where(e => e.FinanceMonthId == row.Id).Select(e => new FinanceAmount(e.CategoryId, e.Actual, e.Budget)));
        var monthBalances = accounts
            .Select(a => (a.Name, Balance: balances.FirstOrDefault(b => b.FinanceMonthId == row.Id && b.AccountId == a.Id)?.Balance))
            .Where(a => a.Balance is not null)
            .Select(a => new FinanceBalanceLine(a.Name, a.Balance!.Value))
            .ToList();

        var yearIds = rangeMonths.Where(m => m.Month >= yearStart).Select(m => m.Id).ToList();
        var trend = Enumerable.Range(0, TrendMonths).Select(i => first.AddMonths(i)).Select(m =>
        {
            var found = rangeMonths.FirstOrDefault(r => r.Month == m);
            if (found is null)
            {
                return new FinanceTrendPoint(m, null, null, null);
            }

            var cash = balances.Where(b => b.FinanceMonthId == found.Id).Select(b => b.Balance).ToList();
            return new FinanceTrendPoint(m, Sum(found.Id, FinanceKind.Income), Sum(found.Id, FinanceKind.Expense), cash.Count == 0 ? null : cash.Sum());
        }).ToList();

        return new FinanceReport(
            row.Id,
            row.Month,
            row.IsPublished,
            row.RevisedUtc,
            row.Note,
            lines,
            monthBalances,
            yearIds.Sum(id => Sum(id, FinanceKind.Income)),
            yearIds.Sum(id => Sum(id, FinanceKind.Expense)),
            trend);
    }
}
