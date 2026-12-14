using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class GalleryTests
{
    private sealed class TestUser : ICurrentUser
    {
        public string? UserId => "u1";

        public string? UserName => "Jane Doe";
    }

    private sealed class MemoryImages : IImageStore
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

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero));
    private readonly MemoryImages images = new();
    private readonly ChurchDbContext db;

    public GalleryTests()
    {
        var options = new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditSaveChangesInterceptor(new TestUser(), clock))
            .Options;
        db = new ChurchDbContext(options);
    }

    private ContentStore Store => new(db, new TestUser(), clock, images);

    private GalleryService Gallery => new(db, Store);

    private static GalleryUpload Photo(string? caption = null) => new([1, 2, 3], caption);

    [Fact]
    public void Item_request_ids_are_stable_and_distinct()
    {
        var form = Guid.NewGuid();

        var ids = Enumerable.Range(0, 12).Select(i => GalleryService.ForItem(form, i)).ToList();

        Assert.Equal(12, ids.Distinct().Count());
        Assert.Equal(form, ids[0]);
        Assert.Equal(ids, Enumerable.Range(0, 12).Select(i => GalleryService.ForItem(form, i)));
    }

    [Fact]
    public async Task Upload_adds_each_photo_with_the_shared_caption()
    {
        var outcome = await Gallery.UploadAsync([Photo("  Easter Sunday  "), Photo("  Easter Sunday  "), Photo("  Easter Sunday  ")], Guid.NewGuid(), 0, default);

        Assert.Equal(new GalleryUploadOutcome(3, 0), outcome);
        var list = await Gallery.ListAsync(default);
        Assert.Equal(3, list.Count);
        Assert.All(list, p => Assert.Equal("Easter Sunday", p.Caption));
        Assert.Equal(3, images.Files.Count);
    }

    [Fact]
    public async Task Submitting_the_same_upload_twice_adds_nothing_and_leaves_no_stray_files()
    {
        var form = Guid.NewGuid();
        await Gallery.UploadAsync([Photo(), Photo()], form, 0, default);

        var again = await Gallery.UploadAsync([Photo(), Photo()], form, 0, default);

        Assert.Equal(new GalleryUploadOutcome(0, 2), again);
        Assert.Equal(2, await db.GalleryPhotos.CountAsync());
        Assert.Equal(2, images.Files.Count);
    }

    [Fact]
    public async Task List_orders_by_position_then_newest_first()
    {
        await Gallery.UploadAsync([Photo("old")], Guid.NewGuid(), 0, default);
        clock.Advance(TimeSpan.FromMinutes(5));
        await Gallery.UploadAsync([Photo("new")], Guid.NewGuid(), 0, default);
        await Gallery.UploadAsync([Photo("last")], Guid.NewGuid(), 5, default);
        await Gallery.UploadAsync([Photo("first")], Guid.NewGuid(), -1, default);

        var captions = (await Gallery.ListAsync(default)).Select(p => p.Caption).ToList();

        Assert.Equal(["first", "new", "old", "last"], captions);
    }

    [Fact]
    public async Task A_batch_shows_in_the_order_it_was_chosen()
    {
        await Gallery.UploadAsync([Photo("a"), Photo("b"), Photo("c")], Guid.NewGuid(), 0, default);

        var captions = (await Gallery.ListAsync(default)).Select(p => p.Caption).ToList();

        Assert.Equal(["a", "b", "c"], captions);
    }

    [Fact]
    public async Task Deleting_a_photo_removes_its_file()
    {
        await Gallery.UploadAsync([Photo("x")], Guid.NewGuid(), 0, default);
        var photo = await db.GalleryPhotos.AsNoTracking().SingleAsync();

        await Store.DeleteAsync<GalleryPhoto>(photo.Id, photo.RowVersion, default);

        Assert.Empty(images.Files);
        Assert.Empty(await Gallery.ListAsync(default));
    }
}
