using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class SampleContentTests
{
    private sealed class Admin : ICurrentUser
    {
        public string? UserId => "a";

        public string? UserName => "Ada Admin";
    }

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 16, 15, 0, 0, TimeSpan.Zero));
    private readonly string dbName = Guid.NewGuid().ToString();

    private ChurchDbContext Db()
    {
        var db = new ChurchDbContext(new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(dbName)
            .AddInterceptors(new AuditSaveChangesInterceptor(new Admin(), clock))
            .Options);
        db.Database.EnsureCreated(); // roles and the settings row
        return db;
    }

    private SampleContentService Samples(ChurchDbContext db) => new(db, new Admin(), clock);

    [Fact]
    public async Task Loading_fills_every_part_of_the_site_once()
    {
        using (var db = Db())
        {
            var status = await Samples(db).LoadAsync(default);
            foreach (var (type, _) in SampleContentService.Kinds)
            {
                Assert.True(status.Counts.GetValueOrDefault(type) > 0, $"No sample {type}");
            }
        }

        using (var db = Db())
        {
            var before = await db.NewsPosts.CountAsync();
            var again = await Samples(db).LoadAsync(default); // already loaded: nothing added
            Assert.Equal(before, await db.NewsPosts.CountAsync());
            Assert.Equal(12, await db.FinanceMonths.CountAsync(m => m.IsPublished));
            Assert.Equal(12, again.Counts[nameof(FinanceMonth)]);
        }

        using var read = Db();
        var members = await read.Users.Where(u => u.Email!.EndsWith("@" + SampleContent.EmailDomain)).ToListAsync();
        Assert.Equal(SampleContent.Members.Count, members.Count);
        Assert.All(members, m => Assert.Null(m.PasswordHash)); // nobody can sign in as them
        Assert.All(members, m => Assert.Equal(ApprovalStatus.Approved, m.ApprovalStatus));
        var directory = await new DirectoryService(read).SearchAsync(null, 1, default);
        Assert.Equal(SampleContent.Members.Count, directory.TotalCount);
    }

    [Fact]
    public async Task Existing_content_is_kept_and_wins_over_samples()
    {
        using (var db = Db())
        {
            db.SitePages.Add(new SitePage { Slug = "our-history", Title = "Our real history", Body = "Real.", RequestId = Guid.NewGuid(), IsDraft = false });
            db.NewsPosts.Add(new NewsPost { Title = "Real news", Body = "Real.", RequestId = Guid.NewGuid() });
            await db.SaveChangesAsync();
            await Samples(db).LoadAsync(default);
        }

        using (var db = Db())
        {
            Assert.Single(db.SitePages.Where(p => p.Slug == "our-history"));
            var result = await Samples(db).RemoveAsync(default);
            Assert.Equal(0, result.Kept);
            Assert.True(result.Removed > 100);
        }

        using var read = Db();
        Assert.Equal("Real news", (await read.NewsPosts.SingleAsync()).Title);
        Assert.Equal("Our real history", (await read.SitePages.SingleAsync()).Title);
        Assert.Empty(read.ChurchEvents);
        Assert.Empty(read.AttendanceRecords);
        Assert.Empty(read.FinanceMonths);
        Assert.Empty(read.FinanceEntries);
        Assert.Empty(read.Gifts);
        Assert.Empty(read.Deposits);
        Assert.Empty(read.Givers);
        Assert.Empty(read.HistoryMilestones);
        Assert.Empty(read.HistoryPeople);
        Assert.Empty(read.FinanceCategories);
        Assert.Empty(read.GalleryPhotos);
        Assert.Empty(read.PrayerRequests);
        Assert.Empty(read.SampleRecords);
        Assert.False(await read.Users.AnyAsync(u => u.Email!.EndsWith("@" + SampleContent.EmailDomain)));
    }

    [Fact]
    public async Task Sample_finance_lines_used_by_a_real_month_stay()
    {
        int electric;
        using (var db = Db())
        {
            await Samples(db).LoadAsync(default);
            electric = (await db.FinanceCategories.SingleAsync(c => c.Name == "Electric")).Id;
            var real = new FinanceMonth { Month = new DateOnly(2026, 12, 1), RequestId = Guid.NewGuid() };
            db.FinanceMonths.Add(real);
            await db.SaveChangesAsync();
            db.FinanceEntries.Add(new FinanceEntry { FinanceMonthId = real.Id, CategoryId = electric, Actual = 400m });
            await db.SaveChangesAsync();
        }

        using (var db = Db())
        {
            var result = await Samples(db).RemoveAsync(default);
            Assert.Equal(2, result.Kept); // Electric and its group, Utilities
        }

        using var read = Db();
        Assert.True(await read.FinanceCategories.AnyAsync(c => c.Id == electric));
        Assert.Single(read.FinanceMonths);
        Assert.Equal(2, await read.SampleRecords.CountAsync());
    }

    [Fact]
    public void Made_up_figures_are_the_same_every_time()
    {
        Assert.Equal(SampleContent.Amount(420m, 3, "Electric"), SampleContent.Amount(420m, 3, "Electric"));
        Assert.InRange(SampleContent.Amount(1000m, 5, "Tithes"), 920m, 1080m);
        Assert.InRange(SampleContent.Attendance(1, 10), 100, 140);
    }
}
