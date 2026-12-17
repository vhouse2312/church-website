using Church.Core;
using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class FinanceRuleTests
{
    private static readonly FinanceCategoryInfo[] Categories =
    [
        new(1, null, "Tithes", FinanceKind.Income, 10, true),
        new(2, null, "Utilities", FinanceKind.Expense, 20, true),
        new(3, 2, "Electric", FinanceKind.Expense, 10, true),
        new(4, 2, "Water", FinanceKind.Expense, 20, true),
        new(5, null, "Salaries", FinanceKind.Expense, 10, true),
        new(6, 5, "Pastor", FinanceKind.Expense, 10, true),
        new(7, null, "Missions", FinanceKind.Expense, 30, true),
        new(8, 7, "Water", FinanceKind.Expense, 10, true), // same name as under Utilities
    ];

    private static readonly FinanceAccountInfo[] Accounts = [new(1, "Operating checking", 0, true)];

    [Fact]
    public void Groups_add_up_their_lines_and_empty_lines_are_left_out()
    {
        var lines = FinanceRules.Build(Categories, [new(1, 1000m, 1200m), new(3, 300m, 350m), new(4, 50m, null), new(6, 2000m, 2000m)]);

        Assert.Equal(["Tithes", "Salaries", "Utilities"], lines.Select(l => l.Name)); // income first, then by position
        var utilities = lines.Single(l => l.Name == "Utilities");
        Assert.Equal(350m, utilities.Actual);
        Assert.Equal(350m, utilities.Budget);
        Assert.Equal(["Electric", "Water"], utilities.Children.Select(c => c.Name));
        Assert.Equal(1000m, FinanceRules.Total(lines, FinanceKind.Income));
        Assert.Equal(2350m, FinanceRules.Total(lines, FinanceKind.Expense));
        Assert.Equal(2350m, FinanceRules.BudgetTotal(lines, FinanceKind.Expense));
    }

    [Theory]
    [InlineData("$1,234.56", 1234.56)]
    [InlineData("1234.5", 1234.50)]
    [InlineData("(45.00)", -45)]
    [InlineData("-12.345", -12.35)]
    public void Amounts_are_read_to_the_cent(string text, double expected)
    {
        Assert.True(FinanceRules.TryParseAmount(text, out var value));
        Assert.Equal((decimal)expected, value);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("100000000")]
    public void Bad_amounts_are_refused(string text) => Assert.False(FinanceRules.TryParseAmount(text, out _));

    [Fact]
    public void Csv_rows_match_categories_and_balances()
    {
        var csv = "Line,Actual,Budget\nTithes,\"8,450.00\",9000\nElectric,412.17,450\nUtilities / Water,88.40,\nBalance: Operating checking,24310.55\n";
        var result = FinanceCsv.Parse(csv, Categories, Accounts);

        Assert.Empty(result.Errors);
        Assert.Equal((8450.00m, 9000m), result.Lines[1]);
        Assert.Equal((412.17m, 450m), result.Lines[3]);
        Assert.Equal((88.40m, (decimal?)null), result.Lines[4]);
        Assert.Equal(24310.55m, result.Balances[1]);
    }

    [Fact]
    public void Pasted_spreadsheet_rows_use_tabs()
    {
        var result = FinanceCsv.Parse("Tithes\t8,450.00\t9,000.00", Categories, Accounts);
        Assert.Empty(result.Errors);
        Assert.Equal((8450m, 9000m), result.Lines[1]);
    }

    [Fact]
    public void Csv_problems_are_reported_by_row()
    {
        var csv = "Tithes,100\nWater,5\nUtilities,10\nNope,1\nElectric,abc\nTithes,1\nBalance: Savings,5";
        var errors = FinanceCsv.Parse(csv, Categories, Accounts).Errors;

        Assert.Equal([2, 3, 4, 5, 6, 7], errors.Select(e => e.Row));
        Assert.Contains("Group / Water", errors[0].Message, StringComparison.Ordinal); // used in two groups
        Assert.Contains("is a group", errors[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Month_keys_round_trip()
    {
        var month = new DateOnly(2026, 11, 1);
        Assert.Equal("2026-11", FinanceRules.MonthKey(month));
        Assert.Equal(month, FinanceRules.ParseMonthKey("2026-11"));
        Assert.Null(FinanceRules.ParseMonthKey("2026-13"));
        Assert.Null(FinanceRules.ParseMonthKey(null));
    }

    [Fact]
    public void Audit_fields_that_are_already_words_are_shown_as_they_are() =>
        Assert.Equal("Electric (Utilities): actual", AuditLabels.Field("Electric (Utilities): actual"));
}

public class FinanceDataTests
{
    private sealed class Treasurer : ICurrentUser
    {
        public string? UserId => "t";

        public string? UserName => "Tess Treasurer";
    }

    private sealed class NoImages : IImageStore
    {
        public Task SaveAsync(string key, byte[] webp, CancellationToken cancellationToken) => Task.CompletedTask;

        public Stream? OpenRead(string key) => null;

        public void Delete(string key)
        {
        }
    }

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
    private readonly string dbName = Guid.NewGuid().ToString();

    private ChurchDbContext Db() => new(new DbContextOptionsBuilder<ChurchDbContext>()
        .UseInMemoryDatabase(dbName)
        .AddInterceptors(new AuditSaveChangesInterceptor(new Treasurer(), clock))
        .Options);

    private FinanceMonthService Months(ChurchDbContext db)
    {
        var user = new Treasurer();
        return new FinanceMonthService(db, new ContentStore(db, user, clock, new NoImages()), new AuditService(db, user, clock), user, clock);
    }

    private async Task<(int Tithes, int Electric, int Account)> SeedAsync()
    {
        using var db = Db();
        var tithes = new FinanceCategory { Name = "Tithes", Kind = FinanceKind.Income, RequestId = Guid.NewGuid() };
        var utilities = new FinanceCategory { Name = "Utilities", Kind = FinanceKind.Expense, RequestId = Guid.NewGuid() };
        db.AddRange(tithes, utilities);
        await db.SaveChangesAsync();
        var electric = new FinanceCategory { Name = "Electric", Kind = FinanceKind.Expense, ParentId = utilities.Id, RequestId = Guid.NewGuid() };
        var account = new FinanceAccount { Name = "Checking", RequestId = Guid.NewGuid() };
        db.AddRange(electric, account);
        await db.SaveChangesAsync();
        return (tithes.Id, electric.Id, account.Id);
    }

    private async Task<byte[]> RowVersionAsync(int id)
    {
        using var db = Db();
        return (await db.FinanceMonths.AsNoTracking().SingleAsync(m => m.Id == id)).RowVersion;
    }

    [Fact]
    public async Task A_new_month_carries_over_last_months_budgets()
    {
        var (tithes, electric, _) = await SeedAsync();
        int october;
        using (var db = Db())
        {
            october = (await Months(db).CreateAsync(new DateOnly(2026, 10, 15), Guid.NewGuid(), default)).Id;
        }

        using (var db = Db())
        {
            var changes = new FinanceMonthChanges(null, [new(tithes, 900m, 1000m), new(electric, 300m, null)], new Dictionary<int, decimal?>());
            Assert.True((await Months(db).SaveAsync(october, await RowVersionAsync(october), changes, default)).Succeeded);
        }

        using (var db = Db())
        {
            var november = await Months(db).CreateAsync(new DateOnly(2026, 11, 1), Guid.NewGuid(), default);
            var detail = await Months(db).GetAsync(november.Id, default);
            Assert.Equal(new DateOnly(2026, 11, 1), detail!.Month.Month);
            Assert.Equal(1000m, detail.Amounts[tithes].Budget);
            Assert.Null(detail.Amounts[tithes].Actual);
            Assert.False(detail.Amounts.ContainsKey(electric)); // no budget to carry
        }
    }

    [Fact]
    public async Task Changes_after_publishing_mark_the_month_revised_and_are_audited_on_the_month()
    {
        var (tithes, _, account) = await SeedAsync();
        int id;
        using (var db = Db())
        {
            id = (await Months(db).CreateAsync(new DateOnly(2026, 11, 1), Guid.NewGuid(), default)).Id;
            var changes = new FinanceMonthChanges(null, [new(tithes, 900m, null)], new Dictionary<int, decimal?> { [account] = 5000m });
            await Months(db).SaveAsync(id, await RowVersionAsync(id), changes, default);
        }

        using (var db = Db())
        {
            Assert.True((await Months(db).PublishAsync(id, await RowVersionAsync(id), true, default)).Succeeded);
        }

        using (var db = Db())
        {
            Assert.Null((await db.FinanceMonths.SingleAsync(m => m.Id == id)).RevisedUtc);
            var fix = new FinanceMonthChanges(null, [new(tithes, 950m, null)], new Dictionary<int, decimal?>());
            Assert.True((await Months(db).SaveAsync(id, await RowVersionAsync(id), fix, default)).Succeeded);
        }

        using var read = Db();
        Assert.NotNull((await read.FinanceMonths.SingleAsync(m => m.Id == id)).RevisedUtc);
        var rows = await read.AuditEntries.Where(a => a.EntityType == nameof(FinanceMonth) && a.Field == "Tithes: actual").OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal("900.00", rows[1].OldValue);
        Assert.Equal("950.00", rows[1].NewValue);
        Assert.Equal("Tess Treasurer", rows[1].UserName);
    }

    [Fact]
    public async Task Sending_the_same_month_form_twice_is_not_a_conflict()
    {
        var (tithes, _, _) = await SeedAsync();
        int id;
        using (var db = Db())
        {
            id = (await Months(db).CreateAsync(new DateOnly(2026, 11, 1), Guid.NewGuid(), default)).Id;
        }

        var rowVersion = await RowVersionAsync(id);
        var changes = new FinanceMonthChanges("Thank you", [new(tithes, 900m, null)], new Dictionary<int, decimal?>());
        using (var db = Db())
        {
            Assert.True((await Months(db).SaveAsync(id, rowVersion, changes, default)).Succeeded);
        }

        using (var db = Db())
        {
            // Same values from the same (now stale) form: nothing to save, so no conflict.
            var again = await Months(db).SaveAsync(id, rowVersion, changes, default);
            Assert.True(again.Succeeded);
            Assert.False(again.IsConflict);
        }
    }

    [Fact]
    public async Task Published_months_cannot_be_deleted()
    {
        var (tithes, _, _) = await SeedAsync();
        int id;
        using (var db = Db())
        {
            id = (await Months(db).CreateAsync(new DateOnly(2026, 11, 1), Guid.NewGuid(), default)).Id;
            await Months(db).SaveAsync(id, await RowVersionAsync(id), new FinanceMonthChanges(null, [new(tithes, 1m, null)], new Dictionary<int, decimal?>()), default);
        }

        using (var db = Db())
        {
            await Months(db).PublishAsync(id, await RowVersionAsync(id), true, default);
        }

        using var del = Db();
        var outcome = await Months(del).DeleteAsync(id, await RowVersionAsync(id), default);
        Assert.False(outcome.Succeeded);
        Assert.True(await del.FinanceMonths.AnyAsync(m => m.Id == id));
    }

    [Fact]
    public async Task Members_report_shows_published_months_only_with_year_totals()
    {
        var (tithes, electric, account) = await SeedAsync();
        async Task<int> MonthAsync(DateOnly month, decimal income, decimal power, decimal cash, bool publish)
        {
            int id;
            using (var db = Db())
            {
                id = (await Months(db).CreateAsync(month, Guid.NewGuid(), default)).Id;
                await Months(db).SaveAsync(id, await RowVersionAsync(id), new FinanceMonthChanges(null, [new(tithes, income, null), new(electric, power, 400m)], new Dictionary<int, decimal?> { [account] = cash }), default);
            }

            if (publish)
            {
                using var db = Db();
                await Months(db).PublishAsync(id, await RowVersionAsync(id), true, default);
            }

            return id;
        }

        await MonthAsync(new DateOnly(2025, 12, 1), 500m, 100m, 1000m, publish: true);
        await MonthAsync(new DateOnly(2026, 10, 1), 1000m, 300m, 2000m, publish: true);
        await MonthAsync(new DateOnly(2026, 11, 1), 1200m, 350m, 2500m, publish: true);
        await MonthAsync(new DateOnly(2026, 12, 1), 9999m, 1m, 1m, publish: false);

        using var read = Db();
        var reports = new FinanceReportService(read);
        var latest = await reports.ReportAsync(null, includeDraft: false, default);
        Assert.NotNull(latest);
        Assert.Equal(new DateOnly(2026, 11, 1), latest.Month);
        Assert.Equal(1200m, latest.Income);
        Assert.Equal(350m, latest.Expenses);
        Assert.Equal(850m, latest.Net);
        Assert.Equal(2500m, latest.Cash);
        Assert.Equal(2200m, latest.YearIncome); // October + November 2026, not December 2025
        Assert.Equal(12, latest.Trend.Count);
        Assert.Equal(500m, latest.Trend[0].Income); // December 2025
        Assert.Null(latest.Trend[1].Income); // January 2026: not reported

        Assert.Null(await reports.ReportAsync(new DateOnly(2026, 12, 1), includeDraft: false, default));
        Assert.NotNull(await reports.ReportAsync(new DateOnly(2026, 12, 1), includeDraft: true, default));
        Assert.Equal([new DateOnly(2026, 11, 1), new DateOnly(2026, 10, 1), new DateOnly(2025, 12, 1)], await reports.PublishedMonthsAsync(default));
    }
}
