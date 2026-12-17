using Church.Core;
using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class AuditLabelTests
{
    [Theory]
    [InlineData("NewsPost", "News post")]
    [InlineData("SickListEntry", "Sick and shut-in")]
    [InlineData("SomethingNew", "Something new")]
    public void Record_types_read_plainly(string type, string expected) => Assert.Equal(expected, AuditLabels.Entity(type));

    [Theory]
    [InlineData("(created)", "Added")]
    [InlineData("(deleted)", "Deleted")]
    [InlineData("ServiceTimes", "Service times")]
    [InlineData("FacebookUrl", "Facebook")]
    [InlineData("CreatedUtc", "Created")]
    [InlineData("YouTubeChannelId", "YouTube channel ID")]
    [InlineData("SortOrder", "Position")]
    [InlineData("Title", "Title")]
    public void Fields_read_plainly(string field, string expected) => Assert.Equal(expected, AuditLabels.Field(field));
}

public class LastChangedTests
{
    private sealed class Leader(string name) : ICurrentUser
    {
        public string? UserId => name;

        public string? UserName => name;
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

    private ChurchDbContext Db(string user) => new(new DbContextOptionsBuilder<ChurchDbContext>()
        .UseInMemoryDatabase(dbName)
        .AddInterceptors(new AuditSaveChangesInterceptor(new Leader(user), clock))
        .Options);

    private ContentStore Store(ChurchDbContext db, string user) => new(db, new Leader(user), clock, new NoImages());

    [Fact]
    public async Task Each_item_shows_its_latest_change_and_who_made_it()
    {
        using var ada = Db("Ada");
        var first = await Store(ada, "Ada").CreateAsync(new NewsPost { Title = "One", Body = "x", RequestId = Guid.NewGuid() }, ImageChange.Keep, null, default);
        var second = await Store(ada, "Ada").CreateAsync(new NewsPost { Title = "Two", Body = "x", RequestId = Guid.NewGuid() }, ImageChange.Keep, null, default);

        clock.Advance(TimeSpan.FromHours(2));
        using var ben = Db("Ben");
        var post = await ben.NewsPosts.AsNoTracking().SingleAsync(p => p.Id == second.Id);
        await Store(ben, "Ben").UpdateAsync<NewsPost>(second.Id, post.RowVersion, p => p.Title = "Two (edited)", ImageChange.Keep, null, default);

        var map = await new AuditService(ben, new Leader("Ben"), clock)
            .LastChangedAsync(nameof(NewsPost), [first.Id, second.Id, 999], TimeZoneInfo.Utc, default);

        Assert.Equal("Ada", map.Get(first.Id)?.UserName);
        Assert.Equal("Ben", map.Get(second.Id)?.UserName);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, map.Get(second.Id)?.UtcTime);
        Assert.Null(map.Get(999));
        Assert.StartsWith("Last changed ", map.Describe(second.Id));
        Assert.EndsWith(" by Ben", map.Describe(second.Id));
    }

    [Fact]
    public async Task An_empty_list_needs_no_query()
    {
        using var db = Db("Ada");
        var map = await new AuditService(db, new Leader("Ada"), clock).LastChangedAsync(nameof(NewsPost), [], TimeZoneInfo.Utc, default);
        Assert.Same(LastChangedMap.Empty, map);
    }
}
