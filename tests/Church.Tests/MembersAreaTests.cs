using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class AttendanceRuleTests
{
    [Fact]
    public void Services_come_from_settings_lines_without_duplicates()
    {
        Assert.Equal(["Sunday School", "Morning Worship"], Attendance.Services("Sunday School\n  Morning Worship \n\nsunday school\n"));
    }

    [Fact]
    public void Empty_settings_give_one_default_service()
    {
        Assert.Equal([Attendance.DefaultService], Attendance.Services(null));
        Assert.Equal([Attendance.DefaultService], Attendance.Services(" \n "));
    }

    [Theory]
    [InlineData("2026-12-13", "2026-12-13")] // Sunday
    [InlineData("2026-12-16", "2026-12-13")] // Wednesday
    [InlineData("2026-12-19", "2026-12-13")] // Saturday
    public void Most_recent_sunday(string today, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), Attendance.MostRecentSunday(DateOnly.Parse(today)));

    [Theory]
    [InlineData("2026-12-16", "2026-12-16", "today")]
    [InlineData("2026-12-13", "2026-12-16", "last Sunday")]
    [InlineData("2026-12-06", "2026-12-16", "on Sunday, December 6")]
    [InlineData("2026-12-10", "2026-12-16", "on Thursday, December 10")]
    public void When_phrase(string date, string today, string expected) =>
        Assert.Equal(expected, Attendance.WhenPhrase(DateOnly.Parse(date), DateOnly.Parse(today)));
}

public class AttendanceTrendTests
{
    private static readonly DateOnly From = new(2026, 10, 1);
    private static readonly DateOnly To = new(2026, 12, 16);

    [Fact]
    public void Lines_up_counts_by_date_with_gaps_for_missing_services()
    {
        var trend = AttendanceTrend.Build(
            [
                new(new DateOnly(2026, 12, 6), "Worship", 120, 3),
                new(new DateOnly(2026, 12, 6), "Sunday School", 40, null),
                new(new DateOnly(2026, 12, 10), "Bible Study", 18, 1),
                new(new DateOnly(2026, 12, 13), "Worship", 130, 2),
                new(new DateOnly(2025, 1, 5), "Worship", 999, 9), // outside the period
            ],
            ["Sunday School", "Worship"],
            From,
            To);

        Assert.Equal([new(2026, 12, 6), new(2026, 12, 10), new(2026, 12, 13)], trend.Dates);
        Assert.Equal(["Sunday School", "Worship", "Bible Study"], trend.Services); // settings order, then others
        Assert.Equal([120, null, 130], trend.CountsFor("Worship"));
        Assert.Equal([40, null, null], trend.CountsFor("Sunday School"));
        Assert.Equal([new(2026, 10, 1), new(2026, 11, 1), new(2026, 12, 1)], trend.Months);
        Assert.Equal([0, 0, 6], trend.VisitorsByMonth);
        Assert.Equal(6, trend.TotalVisitors);

        var worship = trend.Summaries.Single(s => s.Service == "Worship");
        Assert.Equal(125, worship.Average);
        Assert.Equal(130, worship.Highest);
        Assert.Equal(130, worship.Latest);
        Assert.Equal(2, worship.Times);
    }

    [Fact]
    public void No_points_is_empty()
    {
        var trend = AttendanceTrend.Build([], [Attendance.DefaultService], From, To);
        Assert.True(trend.IsEmpty);
        Assert.Empty(trend.Services);
        Assert.Equal(0, trend.TotalVisitors);
    }
}

public class PrayerRuleTests
{
    [Fact]
    public void Pastor_only_requests_are_seen_by_the_writer_and_the_pastor()
    {
        Assert.True(PrayerRules.CanSee(PrayerAudience.PastorOnly, "w", "w", viewerIsPastor: false));
        Assert.True(PrayerRules.CanSee(PrayerAudience.PastorOnly, "w", "p", viewerIsPastor: true));
        Assert.False(PrayerRules.CanSee(PrayerAudience.PastorOnly, "w", "m", viewerIsPastor: false));
        Assert.True(PrayerRules.CanSee(PrayerAudience.Church, "w", "m", viewerIsPastor: false));
    }

    [Fact]
    public void Only_the_writer_edits_but_leaders_can_remove_church_requests()
    {
        Assert.True(PrayerRules.CanEdit("w", "w"));
        Assert.False(PrayerRules.CanEdit("w", "p"));

        Assert.True(PrayerRules.CanRemove(PrayerAudience.Church, "w", "leader", viewerIsPastor: false, viewerManagesContent: true));
        Assert.False(PrayerRules.CanRemove(PrayerAudience.Church, "w", "m", viewerIsPastor: false, viewerManagesContent: false));
        Assert.False(PrayerRules.CanRemove(PrayerAudience.PastorOnly, "w", "leader", viewerIsPastor: false, viewerManagesContent: true));
        Assert.True(PrayerRules.CanRemove(PrayerAudience.PastorOnly, "w", "p", viewerIsPastor: true, viewerManagesContent: true));
    }

    [Fact]
    public void Hidden_names_show_to_others_as_a_church_member()
    {
        Assert.Equal(PrayerRules.HiddenName, PrayerRules.DisplayName(false, "Ann Lee", viewerSeesNames: false));
        Assert.Equal("Ann Lee", PrayerRules.DisplayName(false, "Ann Lee", viewerSeesNames: true));
        Assert.Equal("Ann Lee", PrayerRules.DisplayName(true, "Ann Lee", viewerSeesNames: false));
    }
}

public class MembersAreaDataTests
{
    private sealed class Member : ICurrentUser
    {
        public string? UserId => "w";

        public string? UserName => "Wanda Writer";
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
        .AddInterceptors(new AuditSaveChangesInterceptor(new Member(), clock))
        .Options);

    private ContentStore Store(ChurchDbContext db) => new(db, new Member(), clock, new NoImages());

    private static ApplicationUser User(string id, string first, string last, bool listed, ApprovalStatus status = ApprovalStatus.Approved) => new()
    {
        Id = id,
        UserName = $"{id}@example.test",
        Email = $"{id}@example.test",
        FirstName = first,
        LastName = last,
        PhoneNumber = "555-0100",
        ApprovalStatus = status,
        ListInDirectory = listed,
        DirectoryShowPhone = true,
    };

    [Fact]
    public async Task Directory_lists_only_approved_members_who_opted_in_and_hides_unchosen_details()
    {
        using (var db = Db())
        {
            db.Users.AddRange(
                User("a", "Ann", "Baker", listed: true),
                User("b", "Bob", "Adams", listed: true),
                User("c", "Cal", "Cole", listed: false),
                User("d", "Dee", "Dunn", listed: true, ApprovalStatus.Pending));
            await db.SaveChangesAsync();
        }

        using var read = Db();
        var all = await new DirectoryService(read).SearchAsync(null, 1, default);
        Assert.Equal(["Bob Adams", "Ann Baker"], all.Items.Select(e => e.Name));
        Assert.All(all.Items, e => Assert.Equal("555-0100", e.Phone));
        Assert.All(all.Items, e => Assert.Null(e.Email)); // not chosen

        var search = await new DirectoryService(read).SearchAsync("Bak", 1, default);
        Assert.Equal(["Ann Baker"], search.Items.Select(e => e.Name));
    }

    [Fact]
    public async Task Pastor_only_requests_are_listed_for_the_pastor_and_the_writer_only()
    {
        using (var db = Db())
        {
            var store = Store(db);
            await store.CreateAsync(new PrayerRequest { Body = "Church", SubmittedByUserId = "w", SubmittedByName = "W", RequestId = Guid.NewGuid() }, ImageChange.Keep, null, default);
            await store.CreateAsync(new PrayerRequest { Body = "Private", Audience = PrayerAudience.PastorOnly, SubmittedByUserId = "w", SubmittedByName = "W", RequestId = Guid.NewGuid() }, ImageChange.Keep, null, default);
        }

        using var read = Db();
        var prayers = new PrayerService(read, Store(read));
        Assert.Single((await prayers.ListAsync(PrayerAudience.PastorOnly, "w", false, 1, default)).Items);
        Assert.Single((await prayers.ListAsync(PrayerAudience.PastorOnly, "pastor", true, 1, default)).Items);
        Assert.Empty((await prayers.ListAsync(PrayerAudience.PastorOnly, "someone", false, 1, default)).Items);
        Assert.Single((await prayers.ListAsync(PrayerAudience.Church, "someone", false, 1, default)).Items);
    }

    [Fact]
    public async Task Prayer_request_words_never_reach_the_audit_log()
    {
        int id;
        using (var db = Db())
        {
            var created = await Store(db).CreateAsync(
                new PrayerRequest { Body = "Secret words", Audience = PrayerAudience.PastorOnly, SubmittedByUserId = "w", SubmittedByName = "W", RequestId = Guid.NewGuid() },
                ImageChange.Keep, null, default);
            id = created.Id;
        }

        using (var db = Db())
        {
            var rowVersion = (await db.PrayerRequests.AsNoTracking().SingleAsync(p => p.Id == id)).RowVersion;
            Assert.True((await Store(db).UpdateAsync<PrayerRequest>(id, rowVersion, p => p.Body = "Other secret", ImageChange.Keep, null, default)).Succeeded);
        }

        using var read = Db();
        var rows = await read.AuditEntries.Where(a => a.EntityType == nameof(PrayerRequest)).ToListAsync();
        Assert.Contains(rows, a => a.Field == nameof(PrayerRequest.Body));
        Assert.All(rows, a => Assert.Null(a.OldValue));
        Assert.All(rows, a => Assert.Null(a.NewValue));
    }

    [Fact]
    public async Task Latest_attendance_is_the_most_recent_date_not_in_the_future()
    {
        using (var db = Db())
        {
            db.AttendanceRecords.AddRange(
                new AttendanceRecord { ServiceDate = new(2026, 12, 6), ServiceName = "Worship", Count = 100, RequestId = Guid.NewGuid() },
                new AttendanceRecord { ServiceDate = new(2026, 12, 13), ServiceName = "Worship", Count = 120, RequestId = Guid.NewGuid() },
                new AttendanceRecord { ServiceDate = new(2026, 12, 13), ServiceName = "Sunday School", Count = 35, RequestId = Guid.NewGuid() },
                new AttendanceRecord { ServiceDate = new(2026, 12, 20), ServiceName = "Worship", Count = 1, RequestId = Guid.NewGuid() });
            await db.SaveChangesAsync();
        }

        using var read = Db();
        var latest = await new AttendanceService(read, Store(read)).LatestAsync(new DateOnly(2026, 12, 16), default);
        Assert.NotNull(latest);
        Assert.Equal(new DateOnly(2026, 12, 13), latest.Date);
        Assert.Equal(155, latest.Total);
        Assert.Equal(2, latest.Services.Count);
    }

    [Fact]
    public async Task Sending_the_same_attendance_form_twice_saves_one_record()
    {
        var requestId = Guid.NewGuid();
        using (var db = Db())
        {
            await new AttendanceService(db, Store(db)).CreateAsync(new AttendanceRecord { ServiceDate = new(2026, 12, 13), ServiceName = "Worship", Count = 120, RequestId = requestId }, default);
        }

        using (var db = Db())
        {
            var again = await new AttendanceService(db, Store(db)).CreateAsync(new AttendanceRecord { ServiceDate = new(2026, 12, 13), ServiceName = "Worship", Count = 120, RequestId = requestId }, default);
            Assert.True(again.AlreadyExisted);
        }

        using var read = Db();
        Assert.Equal(1, await read.AttendanceRecords.CountAsync());
    }
}
