using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class GivingTests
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

    private GivingService Giving(ChurchDbContext db)
    {
        var user = new Treasurer();
        return new GivingService(db, new ContentStore(db, user, clock, new NoImages()), new AuditService(db, user, clock), user, clock);
    }

    private async Task<(int Tithes, int Building, int Ann, int Ben)> SeedAsync()
    {
        using var db = Db();
        var tithes = new GivingFund { Name = "Tithes", SortOrder = 10, RequestId = Guid.NewGuid() };
        var building = new GivingFund { Name = "Building fund", SortOrder = 20, RequestId = Guid.NewGuid() };
        var ann = new Giver { Name = "Ann Baker", EnvelopeNumber = "101", AddressLine1 = "1 Main St", RequestId = Guid.NewGuid() };
        var ben = new Giver { Name = "Ben Cole", RequestId = Guid.NewGuid() };
        db.AddRange(tithes, building, ann, ben);
        await db.SaveChangesAsync();
        return (tithes.Id, building.Id, ann.Id, ben.Id);
    }

    private async Task<int> DepositAsync(DateOnly date)
    {
        using var db = Db();
        return (await Giving(db).CreateDepositAsync(date, Guid.NewGuid(), default)).Id;
    }

    private async Task<byte[]> RowVersionAsync(int id)
    {
        using var db = Db();
        return (await db.Deposits.AsNoTracking().SingleAsync(d => d.Id == id)).RowVersion;
    }

    private static DepositChanges Changes(DateOnly date, decimal? slip, params GiftChange[] gifts) => new(date, slip, null, gifts);

    [Fact]
    public async Task Sending_the_same_gift_form_twice_records_each_gift_once()
    {
        var (tithes, _, ann, _) = await SeedAsync();
        var date = new DateOnly(2026, 12, 13);
        var id = await DepositAsync(date);
        var rowVersion = await RowVersionAsync(id);
        var form = Changes(
            date,
            150m,
            new GiftChange(0, ann, tithes, GiftMethod.Check, "1001", 100m, Guid.NewGuid(), false),
            new GiftChange(0, null, tithes, GiftMethod.Cash, null, 50m, Guid.NewGuid(), false),
            new GiftChange(0, null, tithes, GiftMethod.Cash, null, null, Guid.NewGuid(), false)); // blank row

        using (var db = Db())
        {
            Assert.True((await Giving(db).SaveDepositAsync(id, rowVersion, form, default)).Succeeded);
        }

        using (var db = Db())
        {
            var again = await Giving(db).SaveDepositAsync(id, rowVersion, form, default); // stale row version, same rows
            Assert.True(again.Succeeded);
        }

        using var read = Db();
        var detail = await Giving(read).GetDepositAsync(id, default);
        Assert.Equal(2, detail!.Gifts.Count);
        Assert.Equal(150m, detail.Total);
        Assert.Equal(2, await read.AuditEntries.CountAsync(a => a.EntityType == nameof(Deposit) && a.Field == "Gift added"));
    }

    [Fact]
    public async Task Changes_and_removals_are_written_to_the_deposit_history()
    {
        var (tithes, building, ann, _) = await SeedAsync();
        var date = new DateOnly(2026, 12, 13);
        var id = await DepositAsync(date);
        using (var db = Db())
        {
            await Giving(db).SaveDepositAsync(id, await RowVersionAsync(id), Changes(date, null,
                new GiftChange(0, ann, tithes, GiftMethod.Check, "1001", 100m, Guid.NewGuid(), false),
                new GiftChange(0, ann, building, GiftMethod.Check, "1001", 20m, Guid.NewGuid(), false)), default);
        }

        int first, second;
        using (var db = Db())
        {
            var gifts = await db.Gifts.OrderBy(g => g.Id).ToListAsync();
            (first, second) = (gifts[0].Id, gifts[1].Id);
            var outcome = await Giving(db).SaveDepositAsync(id, await RowVersionAsync(id), Changes(date, null,
                new GiftChange(first, ann, tithes, GiftMethod.Check, "1001", 120m, Guid.Empty, false),
                new GiftChange(second, ann, building, GiftMethod.Check, "1001", 20m, Guid.Empty, true)), default);
            Assert.True(outcome.Succeeded);
        }

        using var read = Db();
        Assert.Equal(120m, (await read.Gifts.SingleAsync()).Amount);
        var changed = await read.AuditEntries.SingleAsync(a => a.Field == "Gift changed");
        Assert.Equal("Ann Baker (#101), Tithes, check 1001: 100.00", changed.OldValue);
        Assert.Equal("Ann Baker (#101), Tithes, check 1001: 120.00", changed.NewValue);
        Assert.Equal("Ann Baker (#101), Building fund, check 1001: 20.00", (await read.AuditEntries.SingleAsync(a => a.Field == "Gift removed")).OldValue);
    }

    [Fact]
    public async Task Closed_deposits_cannot_be_changed_or_deleted()
    {
        var (tithes, _, _, _) = await SeedAsync();
        var date = new DateOnly(2026, 12, 13);
        var id = await DepositAsync(date);
        using (var db = Db())
        {
            Assert.True((await Giving(db).SetClosedAsync(id, await RowVersionAsync(id), true, default)).Succeeded);
        }

        using var write = Db();
        var save = await Giving(write).SaveDepositAsync(id, await RowVersionAsync(id),
            Changes(date, null, new GiftChange(0, null, tithes, GiftMethod.Cash, null, 5m, Guid.NewGuid(), false)), default);
        Assert.Equal(GivingService.ClosedMessage, Assert.Single(save.Errors));
        Assert.False((await Giving(write).DeleteDepositAsync(id, await RowVersionAsync(id), default)).Succeeded);
        Assert.Empty(write.Gifts);
    }

    [Fact]
    public async Task Statements_cover_one_year_of_named_gifts_with_totals_by_fund()
    {
        var (tithes, building, ann, ben) = await SeedAsync();
        async Task Give(DateOnly date, params GiftChange[] gifts)
        {
            var id = await DepositAsync(date);
            using var db = Db();
            await Giving(db).SaveDepositAsync(id, await RowVersionAsync(id), Changes(date, null, gifts), default);
        }

        await Give(new DateOnly(2025, 12, 28), new GiftChange(0, ann, tithes, GiftMethod.Check, null, 999m, Guid.NewGuid(), false));
        await Give(
            new DateOnly(2026, 1, 4),
            new GiftChange(0, ann, tithes, GiftMethod.Check, "11", 100m, Guid.NewGuid(), false),
            new GiftChange(0, ann, building, GiftMethod.Check, "11", 25m, Guid.NewGuid(), false),
            new GiftChange(0, null, tithes, GiftMethod.Cash, null, 40m, Guid.NewGuid(), false));
        await Give(new DateOnly(2026, 6, 7), new GiftChange(0, ann, tithes, GiftMethod.Online, null, 100m, Guid.NewGuid(), false), new GiftChange(0, ben, tithes, GiftMethod.Cash, null, 10m, Guid.NewGuid(), false));

        using var read = Db();
        var giving = Giving(read);
        var rows = await giving.StatementRowsAsync(2026, default);
        Assert.Equal(["Ann Baker", "Ben Cole"], rows.Select(r => r.Name));
        Assert.Equal(225m, rows[0].Total);
        Assert.False(rows[1].HasAddress);

        var statement = Assert.Single(await giving.StatementsAsync(2026, ann, default));
        Assert.Equal(3, statement.Lines.Count);
        Assert.Equal(225m, statement.Total);
        Assert.Equal([("Tithes", 200m), ("Building fund", 25m)], statement.ByFund.Select(f => (f.Fund, f.Amount)));

        var year = await giving.YearAsync(2026, default);
        Assert.Equal(275m, year.Total);
        Assert.Equal(40m, year.NoName);
        Assert.Equal([(2026, 225m), (2025, 999m)], await giving.GiverYearsAsync(ann, default));
    }

    [Fact]
    public async Task Funds_and_givers_with_gifts_cannot_be_deleted()
    {
        var (tithes, _, ann, _) = await SeedAsync();
        var date = new DateOnly(2026, 12, 13);
        var id = await DepositAsync(date);
        using (var db = Db())
        {
            await Giving(db).SaveDepositAsync(id, await RowVersionAsync(id), Changes(date, null, new GiftChange(0, ann, tithes, GiftMethod.Cash, null, 5m, Guid.NewGuid(), false)), default);
        }

        using var write = Db();
        var fund = await write.GivingFunds.AsNoTracking().SingleAsync(f => f.Id == tithes);
        var giver = await write.Givers.AsNoTracking().SingleAsync(g => g.Id == ann);
        Assert.False((await Giving(write).DeleteFundAsync(tithes, fund.RowVersion, default)).Succeeded);
        Assert.False((await Giving(write).DeleteGiverAsync(ann, giver.RowVersion, default)).Succeeded);
    }

    [Fact]
    public void Gift_methods_and_funds_add_up_for_the_deposit_slip()
    {
        FundInfo[] funds = [new(1, "Tithes", 10, true), new(2, "Missions", 20, true)];
        GiftLine[] gifts =
        [
            new(1, 1, 2, GiftMethod.Check, "5", 20m, Guid.Empty),
            new(2, 1, 1, GiftMethod.Check, "5", 80m, Guid.Empty),
            new(3, null, 1, GiftMethod.Cash, null, 15.5m, Guid.Empty),
        ];
        Assert.Equal([("Tithes", 95.5m), ("Missions", 20m)], GivingRules.ByFund(gifts, funds).Select(f => (f.Fund, f.Amount)));
        Assert.Equal([(GiftMethod.Cash, 15.5m, 1), (GiftMethod.Check, 100m, 2)], GivingRules.ByMethod(gifts));
        Assert.Equal("No name, Tithes, cash: 15.50", GivingRules.Describe(gifts[2], new Dictionary<int, string>(), funds.ToDictionary(f => f.Id, f => f.Name)));
    }
}
