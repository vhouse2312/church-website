using System.Text.Json;
using System.Xml.Linq;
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

public class PageAddressTests
{
    [Theory]
    [InlineData("Our Pastor", "our-pastor")]
    [InlineData("  C.H.E.S.S. Ministry!  ", "c-h-e-s-s-ministry")]
    [InlineData("Café & Fellowship", "cafe-fellowship")]
    [InlineData("The Clotilda Story — Africatown", "the-clotilda-story-africatown")]
    [InlineData("!!!", "")]
    public void Slugify_makes_clean_addresses(string title, string expected) =>
        Assert.Equal(expected, PageAddress.Slugify(title));

    [Fact]
    public void Slugs_are_capped_without_a_trailing_hyphen()
    {
        var slug = PageAddress.Slugify(string.Join(' ', Enumerable.Repeat("word", 40)));

        Assert.True(slug.Length <= PageAddress.MaxSlugLength);
        Assert.False(slug.EndsWith('-'));
    }

    [Theory]
    [InlineData("our-pastor", true)]
    [InlineData("Our-Pastor", false)]
    [InlineData("our--pastor", false)]
    [InlineData("", false)]
    public void Valid_slugs(string slug, bool valid) => Assert.Equal(valid, PageAddress.IsValidSlug(slug));

    [Fact]
    public void Sections_map_to_paths_both_ways()
    {
        foreach (var section in Enum.GetValues<PageSection>())
        {
            Assert.Equal(section, PageAddress.ParseSection(PageAddress.SectionPath(section)));
            Assert.Matches(PageAddress.SectionPattern, PageAddress.SectionPath(section));
        }

        Assert.Equal(PageSection.About, PageAddress.ParseSection("ABOUT"));
        Assert.Null(PageAddress.ParseSection("account"));
        Assert.Equal("/ministries/youth", PageAddress.Url(PageSection.Ministries, "youth"));
    }
}

public class SeoMarkupTests
{
    [Fact]
    public void Sitemap_is_valid_xml_with_escaped_urls_and_no_duplicates()
    {
        var xml = SeoMarkup.Sitemap([
            new("https://example.org/"),
            new("https://example.org/news/1/a?x=1&y=2", new DateTime(2026, 12, 1)),
            new("https://example.org/"),
        ]);

        var doc = XDocument.Parse(xml);
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var urls = doc.Root!.Elements(ns + "url").ToList();
        Assert.Equal(2, urls.Count);
        Assert.Equal("https://example.org/news/1/a?x=1&y=2", urls[1].Element(ns + "loc")!.Value);
        Assert.Equal("2026-12-01", urls[1].Element(ns + "lastmod")!.Value);
        Assert.Contains("encoding=\"utf-8\"", xml);
    }

    [Fact]
    public void Robots_points_to_the_sitemap_and_hides_private_areas()
    {
        var robots = SeoMarkup.RobotsTxt("https://example.org/sitemap.xml");

        Assert.Contains("Sitemap: https://example.org/sitemap.xml", robots);
        Assert.Contains("Disallow: /account/", robots);
        Assert.Contains("Disallow: /admin/", robots);
    }

    [Fact]
    public void Church_data_is_valid_json_that_cannot_break_out_of_its_script_block()
    {
        var json = SeoMarkup.ChurchJsonLd(new ChurchFacts(
            "Grace </script><script>alert(1)</script> Church", "https://example.org/", null, "(555) 123-4567", null,
            "1 Main St", "Town", "AL", "36610", null, null, ["https://facebook.com/grace"]));

        Assert.DoesNotContain("</script>", json, StringComparison.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal("Church", root.GetProperty("@type").GetString());
        Assert.Equal("Grace </script><script>alert(1)</script> Church", root.GetProperty("name").GetString());
        Assert.Equal("Town", root.GetProperty("address").GetProperty("addressLocality").GetString());
        Assert.False(root.TryGetProperty("email", out _));
    }
}

public class PageAndMessageDataTests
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

    private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero));
    private readonly ChurchDbContext db;

    public PageAndMessageDataTests()
    {
        var options = new DbContextOptionsBuilder<ChurchDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(new AuditSaveChangesInterceptor(new TestUser(), clock))
            .Options;
        db = new ChurchDbContext(options);
    }

    private Task Add(string title, PageSection section, int order, bool draft = false, ContentVisibility visibility = ContentVisibility.Public) =>
        new ContentStore(db, new TestUser(), clock, new NoImages()).CreateAsync(
            new SitePage { Title = title, Slug = PageAddress.Slugify(title), Body = "Text", Section = section, SortOrder = order, IsDraft = draft, Visibility = visibility, RequestId = Guid.NewGuid() },
            ImageChange.Keep, null, default);

    [Fact]
    public async Task Menu_lists_published_pages_in_order_and_hides_members_pages_from_visitors()
    {
        await Add("Our History", PageSection.About, 20);
        await Add("Our Pastor", PageSection.About, 10);
        await Add("Coming Soon", PageSection.About, 5, draft: true);
        await Add("Deacons", PageSection.Ministries, 10, visibility: ContentVisibility.Members);
        var pages = new PageQueries(db, new MemoryCache(new MemoryCacheOptions()));

        var visitor = await pages.PublishedAsync(includeMembers: false, default);
        var member = await pages.PublishedAsync(includeMembers: true, default);

        Assert.Equal(["Our Pastor", "Our History"], visitor.Select(p => p.Title));
        Assert.Equal(["Our Pastor", "Our History", "Deacons"], member.Select(p => p.Title));
        Assert.Equal("/about/our-pastor", visitor[0].Url);
        Assert.Equal(["/about/our-history", "/about/our-pastor"], (await pages.SitemapAsync(default)).Select(p => p.Url).Order());
    }

    [Fact]
    public async Task Menu_is_cached_until_invalidated()
    {
        var pages = new PageQueries(db, new MemoryCache(new MemoryCacheOptions()));
        Assert.Empty(await pages.PublishedAsync(false, default));

        await Add("Our Pastor", PageSection.About, 10);
        Assert.Empty(await pages.PublishedAsync(false, default));

        pages.Invalidate();
        Assert.Single(await pages.PublishedAsync(false, default));
    }

    [Fact]
    public async Task Slug_check_ignores_the_page_being_edited()
    {
        await Add("Our Pastor", PageSection.About, 10);
        var pages = new PageQueries(db, new MemoryCache(new MemoryCacheOptions()));
        var id = (await db.SitePages.SingleAsync()).Id;

        Assert.True(await pages.SlugTakenAsync("our-pastor", null, default));
        Assert.False(await pages.SlugTakenAsync("our-pastor", id, default));
    }

    [Fact]
    public async Task Repeated_form_submits_save_one_message()
    {
        var messages = new MessageService(db, new TestUser(), clock);
        var requestId = Guid.NewGuid();

        await messages.SubmitAsync(new VisitorMessage { Name = "Sam", Email = "sam@example.org", Message = "Hi", RequestId = requestId }, default);
        db.ChangeTracker.Clear();
        await messages.SubmitAsync(new VisitorMessage { Name = "Sam", Email = "sam@example.org", Message = "Hi", RequestId = requestId }, default);

        Assert.Equal(1, await db.VisitorMessages.CountAsync());
        Assert.Equal(1, await messages.UnhandledCountAsync(default));
    }

    [Fact]
    public async Task Marking_done_records_who_and_moves_it_out_of_the_inbox()
    {
        var messages = new MessageService(db, new TestUser(), clock);
        await messages.SubmitAsync(new VisitorMessage { Kind = MessageKind.PlanVisit, Name = "Sam", Phone = "555", VisitDate = new DateOnly(2026, 12, 20), RequestId = Guid.NewGuid() }, default);
        var id = (await db.VisitorMessages.SingleAsync()).Id;

        Assert.True(await messages.SetHandledAsync(id, true, default));

        Assert.Empty((await messages.InboxAsync(handled: false, 1, 20, default)).Items);
        var done = Assert.Single((await messages.InboxAsync(handled: true, 1, 20, default)).Items);
        Assert.Equal(MessageKind.PlanVisit, done.Kind);
        Assert.Equal("Jane Doe", (await messages.GetAsync(id, default))!.HandledByName);
        Assert.False(await messages.SetHandledAsync(id + 99, true, default));
    }
}
