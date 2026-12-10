using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class ContentDataTests
{
    private sealed class TestUser : ICurrentUser
    {
        public string? UserId => "u1";

        public string? UserName => "Jane Doe";
    }

    private sealed class MemoryImageStore : IImageStore
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public Task SaveAsync(string key, byte[] webp, CancellationToken cancellationToken)
        {
            Files[key] = webp;
            return Task.CompletedTask;
        }

        public Stream? OpenRead(string key) => Files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null;

        public void Delete(string key) => Files.Remove(key);
    }

    private static readonly DateTimeOffset Now = new(2026, 3, 4, 19, 5, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider clock = new(Now);
    private readonly MemoryImageStore images = new();
    private readonly ChurchDbContext db;

    public ContentDataTests()
    {
        var options = new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditSaveChangesInterceptor(new TestUser(), clock))
            .Options;
        db = new ChurchDbContext(options);
    }

    private ContentStore Store() => new(db, new TestUser(), clock, images);

    private static NewsPost Post(string title, Action<NewsPost>? configure = null)
    {
        var post = new NewsPost { Title = title, Body = "Body", IsDraft = false, PublishUtc = Now.UtcDateTime.AddDays(-1), RequestId = Guid.NewGuid() };
        configure?.Invoke(post);
        return post;
    }

    [Fact]
    public async Task Double_submit_returns_the_first_record()
    {
        var requestId = Guid.NewGuid();
        var first = await Store().CreateAsync(Post("Picnic", p => p.RequestId = requestId), ImageChange.Keep, null, default);
        db.ChangeTracker.Clear();
        var second = await Store().CreateAsync(Post("Picnic", p => p.RequestId = requestId), ImageChange.Keep, null, default);

        Assert.False(first.AlreadyExisted);
        Assert.True(second.AlreadyExisted);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, await db.NewsPosts.CountAsync());
    }

    [Fact]
    public async Task Created_records_are_audited_with_their_real_id()
    {
        var created = await Store().CreateAsync(Post("Picnic"), ImageChange.Keep, null, default);

        var entry = await db.AuditEntries.SingleAsync(a => a.EntityType == nameof(NewsPost));
        Assert.Equal(AuditSaveChangesInterceptor.CreatedField, entry.Field);
        Assert.Equal(created.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), entry.EntityKey);
        Assert.Equal("Jane Doe", entry.UserName);
    }

    [Fact]
    public async Task Replacing_an_image_deletes_the_old_file()
    {
        var created = await Store().CreateAsync(Post("Picnic"), ImageChange.Replace([1, 2, 3]), null, default);
        var oldKey = Assert.Single(images.Files.Keys);
        db.ChangeTracker.Clear();

        var post = await db.NewsPosts.AsNoTracking().SingleAsync();
        var outcome = await Store().UpdateAsync<NewsPost>(created.Id, post.RowVersion, p => p.Title = "Picnic!", ImageChange.Replace([4, 5]), null, default);

        Assert.True(outcome.Succeeded);
        var newKey = Assert.Single(images.Files.Keys);
        Assert.NotEqual(oldKey, newKey);
        Assert.Equal(newKey, (await db.NewsPosts.AsNoTracking().SingleAsync()).ImageKey);
    }

    [Fact]
    public async Task Readers_only_see_live_posts_they_are_allowed_to_see()
    {
        var store = Store();
        await store.CreateAsync(Post("Live"), ImageChange.Keep, null, default);
        await store.CreateAsync(Post("Draft", p => p.IsDraft = true), ImageChange.Keep, null, default);
        await store.CreateAsync(Post("Scheduled", p => p.PublishUtc = Now.UtcDateTime.AddDays(1)), ImageChange.Keep, null, default);
        await store.CreateAsync(Post("Expired", p => p.ExpireUtc = Now.UtcDateTime.AddHours(-1)), ImageChange.Keep, null, default);
        await store.CreateAsync(Post("Members", p => p.Visibility = ContentVisibility.Members), ImageChange.Keep, null, default);
        await store.CreateAsync(Post("Pinned", p => { p.IsPinned = true; p.PublishUtc = Now.UtcDateTime.AddDays(-30); }), ImageChange.Keep, null, default);
        var news = new NewsQueries(db, clock);

        var visitor = await news.PublishedAsync(includeMembers: false, 1, 10, default);
        var member = await news.PublishedAsync(includeMembers: true, 1, 10, default);

        Assert.Equal(["Pinned", "Live"], visitor.Items.Select(p => p.Title));
        // Same publish time: newer post first.
        Assert.Equal(["Pinned", "Members", "Live"], member.Items.Select(p => p.Title));
        Assert.Equal(6, (await news.AllAsync(1, 10, default)).TotalCount);
    }

    [Fact]
    public async Task Scheduled_verse_wins_over_the_built_in_list_for_its_period()
    {
        var sunday = new DateOnly(2026, 3, 8);
        await Store().CreateAsync(
            new ScriptureVerse { StartDate = sunday, Reference = "Psalm 23:1", Text = "The LORD is my shepherd; I shall not want.", RequestId = Guid.NewGuid() },
            ImageChange.Keep, null, default);
        var scripture = new ScriptureQueries(db);

        var thatWeek = await scripture.CurrentAsync(sunday.AddDays(6), ScriptureMode.Weekly, default);
        var nextWeek = await scripture.CurrentAsync(sunday.AddDays(7), ScriptureMode.Weekly, default);
        var nextDay = await scripture.CurrentAsync(sunday.AddDays(1), ScriptureMode.Daily, default);

        Assert.True(thatWeek.Scheduled);
        Assert.Equal("Psalm 23:1", thatWeek.Reference);
        Assert.False(nextWeek.Scheduled);
        Assert.Equal(ScriptureRotation.Pick(sunday.AddDays(7), ScriptureMode.Weekly).Reference, nextWeek.Reference);
        Assert.False(nextDay.Scheduled);
    }

    [Fact]
    public async Task Repeating_events_expand_in_church_time()
    {
        var zone = Core.ChurchTime.Resolve("America/New_York");
        await Store().CreateAsync(
            new ChurchEvent
            {
                Title = "Sunday Worship",
                StartUtc = Core.ChurchTime.ToUtc(new DateTime(2026, 3, 1, 11, 0, 0), zone),
                DurationMinutes = 90,
                Recurrence = EventRecurrence.Weekly,
                RequestId = Guid.NewGuid(),
            },
            ImageChange.Keep, null, default);
        await Store().CreateAsync(
            new ChurchEvent
            {
                Title = "Members Meeting",
                StartUtc = Core.ChurchTime.ToUtc(new DateTime(2026, 3, 10, 19, 0, 0), zone),
                DurationMinutes = 60,
                Visibility = ContentVisibility.Members,
                RequestId = Guid.NewGuid(),
            },
            ImageChange.Keep, null, default);
        var events = new EventQueries(db);

        var visitor = await events.OccurrencesAsync(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 15), zone, false, default);
        var member = await events.OccurrencesAsync(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 15), zone, true, default);

        Assert.Equal([new DateTime(2026, 3, 1, 11, 0, 0), new DateTime(2026, 3, 8, 11, 0, 0)], visitor.Select(o => o.StartLocal));
        Assert.Equal(3, member.Count);
        Assert.Equal("Members Meeting", member[2].Title); // Mar 1, Mar 8, then Mar 10
    }
}
