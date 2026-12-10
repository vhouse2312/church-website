using Church.Core;
using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class DataTests
{
    private sealed class TestUser(string? id, string? name) : ICurrentUser
    {
        public string? UserId => id;

        public string? UserName => name;
    }

    private sealed class NullPhotoStore : IPhotoStore
    {
        public Task SaveAsync(string key, byte[] full, byte[] thumbnail, CancellationToken cancellationToken) => Task.CompletedTask;

        public Stream? OpenRead(string key, bool thumbnail) => null;

        public void Delete(string key)
        {
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 3, 4, 19, 5, 0, TimeSpan.Zero);

    private static ChurchDbContext NewContext(ICurrentUser? user = null)
    {
        var clock = new FakeTimeProvider(Now);
        var options = new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditSaveChangesInterceptor(user ?? new TestUser("u1", "Jane Doe"), clock))
            .Options;
        return new ChurchDbContext(options);
    }

    [Fact]
    public async Task Changed_fields_are_audited_with_user_and_time()
    {
        await using var db = NewContext();
        db.SiteSettings.Add(new SiteSettings { ChurchName = "Old Name" });
        await db.SaveChangesAsync();

        var settings = await db.SiteSettings.SingleAsync();
        settings.ChurchName = "New Name";
        settings.Tagline = "Hello";
        settings.UpdatedUtc = Now.UtcDateTime; // bookkeeping fields are not audited
        await db.SaveChangesAsync();

        var changes = await db.AuditEntries.Where(a => a.Field != AuditSaveChangesInterceptor.CreatedField).OrderBy(a => a.Field).ToListAsync();
        Assert.Equal(["ChurchName", "Tagline"], changes.Select(c => c.Field));
        var name = changes[0];
        Assert.Equal(("Old Name", "New Name"), (name.OldValue, name.NewValue));
        Assert.Equal(("u1", "Jane Doe"), (name.UserId, name.UserName));
        Assert.Equal(nameof(SiteSettings), name.EntityType);
        Assert.Equal("1", name.EntityKey);
        Assert.Equal(Now.UtcDateTime, name.UtcTime);
    }

    [Fact]
    public async Task Secrets_are_never_audited()
    {
        await using var db = NewContext();
        db.Users.Add(new ApplicationUser { Id = "a", UserName = "a@x.test", Email = "a@x.test", PasswordHash = "h1", SecurityStamp = "s1" });
        await db.SaveChangesAsync();

        var user = await db.Users.SingleAsync();
        user.PasswordHash = "h2";
        user.SecurityStamp = "s2";
        user.AccessFailedCount = 3;
        await db.SaveChangesAsync();

        Assert.DoesNotContain(await db.AuditEntries.ToListAsync(), a => a.Field != AuditSaveChangesInterceptor.CreatedField);
    }

    [Fact]
    public async Task Last_changes_returns_latest_per_field()
    {
        await using var db = NewContext();
        var audit = new AuditService(db, new TestUser("u2", "Sam"), new FakeTimeProvider(Now));
        audit.Record("Thing", "7", "Name", "a", "b");
        await db.SaveChangesAsync();
        db.AuditEntries.Add(new AuditEntry { EntityType = "Thing", EntityKey = "7", Field = "Name", UtcTime = Now.UtcDateTime.AddHours(1), UserName = "Later" });
        await db.SaveChangesAsync();

        var last = await audit.LastChangesAsync("Thing", "7", CancellationToken.None);

        Assert.Equal("Later", last["Name"].UserName);
    }

    [Theory]
    [InlineData("target", false, false, ApprovalStatus.Pending, true)] // own photo, even while pending
    [InlineData("member", true, false, ApprovalStatus.Approved, true)]
    [InlineData("member", true, false, ApprovalStatus.Pending, false)] // guest photo hidden until approved
    [InlineData("leader", true, true, ApprovalStatus.Pending, true)] // leaders see it to approve
    [InlineData("guest", false, false, ApprovalStatus.Approved, false)] // non-members see nothing
    public async Task Photo_visibility_rules(string viewerId, bool isMember, bool managesUsers, ApprovalStatus status, bool visible)
    {
        await using var db = NewContext();
        db.Users.Add(new ApplicationUser { Id = "target", UserName = "t@x.test", PhotoKey = new string('a', 32), ApprovalStatus = status });
        await db.SaveChangesAsync();
        var profiles = new ProfileService(db, new NullPhotoStore(), new AuditService(db, new TestUser(null, null), TimeProvider.System));

        var key = await profiles.VisiblePhotoKeyAsync("target", viewerId, isMember, managesUsers, CancellationToken.None);

        Assert.Equal(visible, key is not null);
    }

    [Fact]
    public void Church_time_converts_utc_to_church_zone()
    {
        var zone = ChurchTime.Resolve("America/Chicago");

        Assert.Equal("Mar 4, 2026 1:05 PM", ChurchTime.Format(Now.UtcDateTime, zone));
        Assert.Equal(TimeZoneInfo.Utc, ChurchTime.Resolve("Not/AZone"));
    }
}
