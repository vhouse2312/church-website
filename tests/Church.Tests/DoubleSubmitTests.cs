using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

/// <summary>The second of two identical submits must not be reported as someone else's conflicting edit.</summary>
public class DoubleSubmitTests
{
    private sealed class Leader : ICurrentUser
    {
        public string? UserId => "u1";

        public string? UserName => "Ada";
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
        .AddInterceptors(new AuditSaveChangesInterceptor(new Leader(), clock))
        .Options);

    private ContentStore Store(ChurchDbContext db) => new(db, new Leader(), clock, new NoImages());

    private async Task<(int Id, byte[] RowVersion)> AddPostAsync()
    {
        using var db = Db();
        var created = await Store(db).CreateAsync(new NewsPost { Title = "Old", Body = "x", RequestId = Guid.NewGuid() }, ImageChange.Keep, null, default);
        var rowVersion = (await db.NewsPosts.AsNoTracking().SingleAsync(p => p.Id == created.Id)).RowVersion;
        return (created.Id, rowVersion);
    }

    // The in-memory provider has no rowversion column, so a "stale" token is simulated with a different value.
    private static byte[] Stale(byte[] rowVersion) => rowVersion.Length == 0 ? [1, 2, 3, 4, 5, 6, 7, 8] : rowVersion.Select(b => (byte)~b).ToArray();

    [Fact]
    public async Task Sending_the_same_edit_twice_succeeds_both_times()
    {
        var (id, rowVersion) = await AddPostAsync();
        using (var first = Db())
        {
            Assert.True((await Store(first).UpdateAsync<NewsPost>(id, rowVersion, p => p.Title = "New", ImageChange.Keep, null, default)).Succeeded);
        }

        using var second = Db();
        var again = await Store(second).UpdateAsync<NewsPost>(id, Stale(rowVersion), p => p.Title = "New", ImageChange.Keep, null, default);

        Assert.True(again.Succeeded);
        Assert.False(again.IsConflict);
        Assert.Equal(1, await second.AuditEntries.CountAsync(a => a.EntityType == nameof(NewsPost) && a.Field == "Title"));
    }

    [Fact]
    public async Task A_different_edit_from_a_stale_form_is_still_a_conflict()
    {
        var (id, rowVersion) = await AddPostAsync();
        using (var first = Db())
        {
            await Store(first).UpdateAsync<NewsPost>(id, rowVersion, p => p.Title = "Mine", ImageChange.Keep, null, default);
        }

        using var second = Db();
        var other = await Store(second).UpdateAsync<NewsPost>(id, Stale(rowVersion), p => p.Title = "Theirs", ImageChange.Keep, null, default);

        Assert.True(other.IsConflict);
        Assert.Equal("Mine", other.Current?.Title);
        Assert.Equal("Mine", (await second.NewsPosts.AsNoTracking().SingleAsync(p => p.Id == id)).Title);
    }

    [Fact]
    public async Task Saving_the_same_site_settings_twice_succeeds()
    {
        using (var seed = Db())
        {
            seed.SiteSettings.Add(new SiteSettings { ChurchName = "Old name", RowVersion = [1] });
            await seed.SaveChangesAsync();
        }

        SiteSettingsService Settings(ChurchDbContext db) => new(db, new MemoryCache(new MemoryCacheOptions()), new Leader(), clock);
        using (var first = Db())
        {
            Assert.True((await Settings(first).SaveAsync(s => s.ChurchName = "New name", [1], default)).Succeeded);
        }

        using var second = Db();
        var again = await Settings(second).SaveAsync(s => s.ChurchName = "New name", [9, 9], default);
        var different = await Settings(second).SaveAsync(s => s.ChurchName = "Other name", [9, 9], default);

        Assert.True(again.Succeeded);
        Assert.True(different.IsConflict);
    }
}
