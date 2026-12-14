using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Church.Tests;

public class ProgramFormatterTests
{
    [Fact]
    public void Order_splits_at_first_colon_space_and_keeps_times_whole()
    {
        var lines = ProgramFormatter.ParseOrder("Prelude\r\n\r\nHymn: Amazing Grace #330\n  Sunday School 9:30 AM  \nScripture: John 3:16: Pastor");

        Assert.Equal(
            [
                new ProgramLine("Prelude", null),
                new ProgramLine("Hymn", "Amazing Grace #330"),
                new ProgramLine("Sunday School 9:30 AM", null),
                new ProgramLine("Scripture", "John 3:16: Pastor"),
            ],
            lines);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n \n")]
    public void Empty_order_has_no_lines(string? text) => Assert.Empty(ProgramFormatter.ParseOrder(text));

    [Fact]
    public void Item_ending_in_colon_without_detail_is_one_line() =>
        Assert.Equal([new ProgramLine("Announcements", null)], ProgramFormatter.ParseOrder("Announcements:"));

    [Theory]
    [InlineData("2026-12-14", "2026-12-20")] // Monday → next Sunday
    [InlineData("2026-12-20", "2026-12-20")] // Sunday → same day
    [InlineData("2026-12-19", "2026-12-20")] // Saturday
    public void Next_sunday(string today, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), ProgramFormatter.NextSunday(DateOnly.Parse(today)));

    [Fact]
    public void Pdf_signature_is_checked()
    {
        Assert.True(PdfFiles.LooksLikePdf("%PDF-1.7\n..."u8));
        Assert.False(PdfFiles.LooksLikePdf("%PDF"u8));
        Assert.False(PdfFiles.LooksLikePdf([0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10]));
    }

    [Theory]
    [InlineData(500, "1 KB")]
    [InlineData(250 * 1024, "250 KB")]
    [InlineData(15 * 1024 * 1024, "15 MB")]
    public void Pdf_size_label(long bytes, string expected) => Assert.Equal(expected, PdfFiles.SizeLabel(bytes));
}

public class SickListRuleTests
{
    [Fact]
    public void Person_key_ignores_case_and_extra_spaces_for_names() =>
        Assert.Equal(SickList.PersonKey(null, "Mary  Ann smith "), SickList.PersonKey("", "mary ann SMITH"));

    [Fact]
    public void Person_key_uses_the_account_when_linked()
    {
        Assert.Equal("u:abc", SickList.PersonKey("abc", "Mary Smith"));
        Assert.NotEqual(SickList.PersonKey("abc", "Mary Smith"), SickList.PersonKey(null, "Mary Smith"));
    }

    [Theory]
    [InlineData("Mary Ann Smith", "MS")]
    [InlineData("deacon", "D")]
    [InlineData("  ", "?")]
    [InlineData("Sis. (Mother) Jones", "SJ")]
    public void Initials(string name, string expected) => Assert.Equal(expected, SickList.Initials(name));
}

public class ProgramAndSickListDataTests
{
    private sealed class TestUser : ICurrentUser
    {
        public string? UserId => "u1";

        public string? UserName => "Jane Doe";
    }

    private sealed class NoImages : IImageStore
    {
        public Task SaveAsync(string key, byte[] webp, CancellationToken cancellationToken) => Task.CompletedTask;

        public Stream? OpenRead(string key) => null;

        public void Delete(string key)
        {
        }
    }

    private sealed class MemoryDocuments : IDocumentStore
    {
        public Dictionary<string, byte[]> Files { get; } = [];

        public Task SaveAsync(string key, byte[] content, CancellationToken cancellationToken)
        {
            Files[key] = content;
            return Task.CompletedTask;
        }

        public Stream? OpenRead(string key) => Files.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null;

        public void Delete(string key) => Files.Remove(key);
    }

    private static readonly byte[] Pdf = "%PDF-1.7 test"u8.ToArray();

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero));
    private readonly MemoryDocuments documents = new();
    private readonly ChurchDbContext db;

    public ProgramAndSickListDataTests()
    {
        var options = new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditSaveChangesInterceptor(new TestUser(), clock))
            .Options;
        db = new ChurchDbContext(options);
    }

    private ContentStore Store => new(db, new TestUser(), clock, new NoImages());

    private ProgramService Programs => new(db, Store, documents);

    private Task<CreateOutcome> AddProgram(string date, bool draft = false, PdfChange? pdf = null) =>
        Programs.CreateAsync(
            new WeeklyProgram { ServiceDate = DateOnly.Parse(date), Title = "Sunday Worship", OrderOfService = "Prelude", IsDraft = draft, RequestId = Guid.NewGuid() },
            pdf ?? PdfChange.Keep,
            default);

    [Fact]
    public async Task Current_program_is_the_next_published_one_then_the_latest_past_one()
    {
        await AddProgram("2026-12-06");
        await AddProgram("2026-12-13");
        await AddProgram("2026-12-20", draft: true);
        await AddProgram("2026-12-27");

        Assert.Equal(DateOnly.Parse("2026-12-27"), (await Programs.CurrentAsync(DateOnly.Parse("2026-12-14"), default))!.ServiceDate);
        Assert.Equal(DateOnly.Parse("2026-12-27"), (await Programs.CurrentAsync(DateOnly.Parse("2026-12-27"), default))!.ServiceDate);
        Assert.Equal(DateOnly.Parse("2026-12-27"), (await Programs.CurrentAsync(DateOnly.Parse("2027-01-05"), default))!.ServiceDate);
        Assert.Equal(DateOnly.Parse("2026-12-13"), (await Programs.CurrentAsync(DateOnly.Parse("2026-12-13"), default))!.ServiceDate);
    }

    [Fact]
    public async Task Drafts_are_hidden_from_the_public_and_their_pdf_too()
    {
        var created = await AddProgram("2026-12-20", draft: true, PdfChange.Replace(Pdf));

        Assert.Null(await Programs.CurrentAsync(DateOnly.Parse("2026-12-14"), default));
        Assert.Null(await Programs.ByDateAsync(DateOnly.Parse("2026-12-20"), includeDrafts: false, default));
        Assert.NotNull(await Programs.ByDateAsync(DateOnly.Parse("2026-12-20"), includeDrafts: true, default));
        Assert.Null(await Programs.OpenPdfAsync(created.Id, includeDrafts: false, default));
        Assert.NotNull(await Programs.OpenPdfAsync(created.Id, includeDrafts: true, default));
        Assert.Empty((await Programs.PublishedListAsync(1, 20, default)).Items);
    }

    [Fact]
    public async Task Replacing_or_removing_the_pdf_deletes_the_old_file()
    {
        var created = await AddProgram("2026-12-20", pdf: PdfChange.Replace(Pdf));
        var first = Assert.Single(documents.Files.Keys);

        var program = await Programs.GetForEditAsync(created.Id, default);
        await Programs.UpdateAsync(created.Id, program!.RowVersion, _ => { }, PdfChange.Replace(Pdf), default);
        var second = Assert.Single(documents.Files.Keys);
        Assert.NotEqual(first, second);
        Assert.Equal(second, (await Programs.GetForEditAsync(created.Id, default))!.PdfKey);

        program = await Programs.GetForEditAsync(created.Id, default);
        await Programs.UpdateAsync(created.Id, program!.RowVersion, _ => { }, PdfChange.Remove, default);
        Assert.Empty(documents.Files);
        Assert.Null((await Programs.GetForEditAsync(created.Id, default))!.PdfKey);
    }

    [Fact]
    public async Task Double_submit_keeps_one_program_and_no_stray_pdf()
    {
        var requestId = Guid.NewGuid();
        WeeklyProgram Make() => new() { ServiceDate = DateOnly.Parse("2026-12-20"), Title = "Sunday Worship", RequestId = requestId };

        var first = await Programs.CreateAsync(Make(), PdfChange.Replace(Pdf), default);
        var second = await Programs.CreateAsync(Make(), PdfChange.Replace(Pdf), default);

        Assert.True(second.AlreadyExisted);
        Assert.Equal(first.Id, second.Id);
        Assert.Single(documents.Files);
        Assert.Equal(1, await db.WeeklyPrograms.CountAsync());
    }

    [Fact]
    public async Task Deleting_a_program_deletes_its_pdf()
    {
        var created = await AddProgram("2026-12-20", pdf: PdfChange.Replace(Pdf));
        var program = await Programs.GetForEditAsync(created.Id, default);

        await Programs.DeleteAsync(created.Id, program!.RowVersion, default);

        Assert.Empty(documents.Files);
        Assert.Equal(0, await db.WeeklyPrograms.CountAsync());
    }

    [Fact]
    public async Task Members_list_shows_active_entries_and_only_approved_photos()
    {
        db.Users.AddRange(
            new ApplicationUser { Id = "approved", UserName = "a", FirstName = "Ann", LastName = "Lee", PhotoKey = "p1", ApprovalStatus = ApprovalStatus.Approved },
            new ApplicationUser { Id = "guest", UserName = "g", FirstName = "Gus", LastName = "Ray", PhotoKey = "p2", ApprovalStatus = ApprovalStatus.Pending });
        await db.SaveChangesAsync();
        var service = new SickListService(db, Store);
        SickListEntry Entry(string name, string? userId, SickListKind kind) =>
            new() { PersonName = name, UserId = userId, Kind = kind, ReviewOn = DateOnly.Parse("2027-01-13"), RequestId = Guid.NewGuid() };

        await service.CreateAsync(Entry("Ann Lee", "approved", SickListKind.ShutIn), default);
        await service.CreateAsync(Entry("Gus Ray", "guest", SickListKind.Sick), default);
        var removed = await service.CreateAsync(Entry("Old Entry", null, SickListKind.Sick), default);
        var entry = await service.GetForEditAsync(removed.Id, default);
        await service.UpdateAsync(removed.Id, entry!.RowVersion, e => e.IsActive = false, default);

        var cards = await service.ActiveAsync(default);

        Assert.Equal(["Gus Ray", "Ann Lee"], cards.Select(c => c.PersonName));
        Assert.Null(cards[0].PhotoUserId);
        Assert.Equal("approved", cards[1].PhotoUserId);
        Assert.Equal("n:OLD ENTRY", (await service.GetForEditAsync(removed.Id, default))!.PersonKey);
    }
}
