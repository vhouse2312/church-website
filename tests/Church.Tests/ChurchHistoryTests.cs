using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class ChurchHistoryTests
{
    private sealed class Leader : ICurrentUser
    {
        public string? UserId => "p";

        public string? UserName => "Pat Pastor";
    }

    private sealed class NoImages : IImageStore
    {
        public Task SaveAsync(string key, byte[] webp, CancellationToken cancellationToken) => Task.CompletedTask;

        public Stream? OpenRead(string key) => null;

        public void Delete(string key)
        {
        }
    }

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 17, 15, 0, 0, TimeSpan.Zero));
    private readonly string dbName = Guid.NewGuid().ToString();
    private readonly MemoryCache cache = new(new MemoryCacheOptions());

    private ChurchDbContext Db()
    {
        var db = new ChurchDbContext(new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(dbName)
            .AddInterceptors(new AuditSaveChangesInterceptor(new Leader(), clock))
            .Options);
        db.Database.EnsureCreated();
        return db;
    }

    private (HistoryService History, PageQueries Pages) Services(ChurchDbContext db)
    {
        var pages = new PageQueries(db, cache);
        var settings = new SiteSettingsService(db, cache, new Leader(), clock);
        return (new HistoryService(db, new ContentStore(db, new Leader(), clock, new NoImages()), settings, pages), pages);
    }

    [Theory]
    [InlineData(1903, "Mobile", "Serving Mobile since 1903")]
    [InlineData(1903, " ", "Founded in 1903")]
    [InlineData(null, "Mobile", null)]
    public void Since_line_uses_the_city_when_there_is_one(int? year, string city, string? expected) =>
        Assert.Equal(expected, ChurchHistory.Since(year, city));

    [Fact]
    public void Years_of_worship_and_valid_years()
    {
        Assert.Equal(123, ChurchHistory.YearsOfWorship(1903, 2026));
        Assert.Null(ChurchHistory.YearsOfWorship(2030, 2026));
        Assert.Null(ChurchHistory.YearsOfWorship(null, 2026));
        Assert.True(ChurchHistory.IsValidYear(1903, 2026));
        Assert.False(ChurchHistory.IsValidYear(2027, 2026));
        Assert.False(ChurchHistory.IsValidYear(1599, 2026));
    }

    [Fact]
    public void Founder_names_read_naturally()
    {
        Assert.Equal("", ChurchHistory.JoinNames([]));
        Assert.Equal("Ann", ChurchHistory.JoinNames(["Ann"]));
        Assert.Equal("Ann and Ben", ChurchHistory.JoinNames(["Ann", "Ben"]));
        Assert.Equal("Ann, Ben and Cy", ChurchHistory.JoinNames(["Ann", "Ben", "Cy"]));
    }

    [Fact]
    public async Task Our_story_joins_the_about_menu_only_once_history_is_entered()
    {
        using var db = Db();
        var (history, pages) = Services(db);
        Assert.DoesNotContain(await pages.PublishedAsync(false, default), p => p.Slug == ChurchHistory.Slug);
        Assert.False((await history.StoryAsync(default)).HasContent);

        var created = await history.CreateMilestoneAsync(new HistoryMilestone { Year = 1903, Title = "First service", RequestId = Guid.NewGuid() }, default);
        Assert.True(created.Succeeded);

        var link = Assert.Single(await pages.PublishedAsync(false, default), p => p.Slug == ChurchHistory.Slug);
        Assert.Equal(ChurchHistory.Url, link.Url);
        Assert.Contains(await pages.SitemapAsync(default), e => e.Url == ChurchHistory.Url);
    }

    [Fact]
    public async Task Summary_is_saved_in_site_settings_and_audited()
    {
        using (var db = Db())
        {
            var (history, _) = Services(db);
            var rowVersion = (await db.SiteSettings.AsNoTracking().SingleAsync()).RowVersion;
            Assert.True((await history.SaveSummaryAsync(1903, "Founded by freed families.", rowVersion, default)).Succeeded);
        }

        using var read = Db();
        var story = await Services(read).History.StoryAsync(default);
        Assert.Equal(1903, story.FoundedYear);
        Assert.True(story.HasContent);
        Assert.Contains(read.AuditEntries, a => a.EntityType == nameof(SiteSettings) && a.Field == "FoundedYear" && a.NewValue == "1903");
    }

    [Fact]
    public async Task Timeline_is_in_year_order_and_people_grouped_founders_first()
    {
        using var db = Db();
        var (history, _) = Services(db);
        await history.CreateMilestoneAsync(new HistoryMilestone { Year = 1950, Title = "New sanctuary", RequestId = Guid.NewGuid() }, default);
        await history.CreateMilestoneAsync(new HistoryMilestone { Year = 1903, Title = "First service", RequestId = Guid.NewGuid() }, default);
        await history.CreatePersonAsync(new HistoryPerson { Name = "Rev. Later", Group = HistoryGroup.Pastor, RequestId = Guid.NewGuid() }, default);
        await history.CreatePersonAsync(new HistoryPerson { Name = "Ann Founder", Group = HistoryGroup.Founder, SortOrder = 20, RequestId = Guid.NewGuid() }, default);
        await history.CreatePersonAsync(new HistoryPerson { Name = "Ben Founder", Group = HistoryGroup.Founder, SortOrder = 10, RequestId = Guid.NewGuid() }, default);

        var story = await history.StoryAsync(default);
        Assert.Equal([1903, 1950], story.Milestones.Select(m => m.Year));
        Assert.Equal([HistoryGroup.Founder, HistoryGroup.Pastor], story.Groups.Select(g => g.Key));
        Assert.Equal(["Ben Founder", "Ann Founder"], story.Groups.First().Select(p => p.Name));
        Assert.Equal("BF", story.People[0].Initials);
    }

    [Fact]
    public async Task Sending_the_add_form_twice_adds_the_event_once()
    {
        using var db = Db();
        var (history, _) = Services(db);
        var requestId = Guid.NewGuid();
        await history.CreateMilestoneAsync(new HistoryMilestone { Year = 1903, Title = "First service", RequestId = requestId }, default);
        var again = await history.CreateMilestoneAsync(new HistoryMilestone { Year = 1903, Title = "First service", RequestId = requestId }, default);

        Assert.True(again.AlreadyExisted);
        Assert.Single(db.HistoryMilestones);
    }
}
