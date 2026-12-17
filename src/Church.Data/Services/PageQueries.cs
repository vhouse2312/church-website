using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Church.Data.Services;

public sealed record PageLink(int Id, PageSection Section, string Slug, string Title, string? Description, ContentVisibility Visibility, int SortOrder, string? ImageKey, string? ImageAlt)
{
    public string Url => PageAddress.Url(Section, Slug);
}

public sealed record PageListItem(int Id, PageSection Section, string Slug, string Title, bool IsDraft, ContentVisibility Visibility, int SortOrder, DateTime? UpdatedUtc)
{
    public string Url => PageAddress.Url(Section, Slug);
}

public sealed record PageDetail(int Id, PageSection Section, string Slug, string Title, string? Description, string Body, bool IsDraft, ContentVisibility Visibility, string? ImageKey, string? ImageAlt, DateTime? UpdatedUtc)
{
    public string Url => PageAddress.Url(Section, Slug);
}

/// <summary>Reads for leader-written pages. The published list (menu, section pages, sitemap) is cached.</summary>
public sealed class PageQueries(ChurchDbContext db, IMemoryCache cache)
{
    private const string CacheKey = "site-pages:published";

    /// <summary>The built-in Our story page, listed first under About once any church history is entered.</summary>
    public static readonly PageLink StoryLink = new(
        0, PageSection.About, ChurchHistory.Slug, "Our story", "How our church began, our founders and the pastors who have served.",
        ContentVisibility.Public, -1, null, null);

    /// <summary>Published pages in menu order, filtered for the viewer.</summary>
    public async Task<IReadOnlyList<PageLink>> PublishedAsync(bool includeMembers, CancellationToken cancellationToken)
    {
        if (!cache.TryGetValue(CacheKey, out IReadOnlyList<PageLink>? all) || all is null)
        {
            all = await db.SitePages.AsNoTracking()
                .Where(p => !p.IsDraft)
                .OrderBy(p => p.Section).ThenBy(p => p.SortOrder).ThenBy(p => p.Title)
                .Select(p => new PageLink(p.Id, p.Section, p.Slug, p.Title, p.Description, p.Visibility, p.SortOrder, p.ImageKey, p.ImageAlt))
                .ToListAsync(cancellationToken);
            if (await StoryExistsAsync(cancellationToken))
            {
                all = [StoryLink, .. all];
            }

            cache.Set(CacheKey, all, TimeSpan.FromMinutes(10));
        }

        return includeMembers ? all : all.Where(p => p.Visibility == ContentVisibility.Public).ToList();
    }

    /// <summary>Call after any page is saved or deleted.</summary>
    public void Invalidate() => cache.Remove(CacheKey);

    public Task<PageDetail?> GetBySlugAsync(string slug, CancellationToken cancellationToken) =>
        db.SitePages.AsNoTracking().Where(p => p.Slug == slug)
            .Select(p => new PageDetail(p.Id, p.Section, p.Slug, p.Title, p.Description, p.Body, p.IsDraft, p.Visibility, p.ImageKey, p.ImageAlt, p.UpdatedUtc))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PageListItem>> AllAsync(CancellationToken cancellationToken) =>
        await db.SitePages.AsNoTracking()
            .OrderBy(p => p.Section).ThenBy(p => p.SortOrder).ThenBy(p => p.Title)
            .Select(p => new PageListItem(p.Id, p.Section, p.Slug, p.Title, p.IsDraft, p.Visibility, p.SortOrder, p.UpdatedUtc))
            .ToListAsync(cancellationToken);

    public Task<SitePage?> GetForEditAsync(int id, CancellationToken cancellationToken) =>
        db.SitePages.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<bool> SlugTakenAsync(string slug, int? exceptId, CancellationToken cancellationToken) =>
        db.SitePages.AnyAsync(p => p.Slug == slug && p.Id != exceptId, cancellationToken);

    /// <summary>Public, published pages with their last change, for the sitemap.</summary>
    public async Task<IReadOnlyList<(string Url, DateTime? UpdatedUtc)>> SitemapAsync(CancellationToken cancellationToken)
    {
        var rows = await db.SitePages.AsNoTracking()
            .Where(p => !p.IsDraft && p.Visibility == ContentVisibility.Public)
            .Select(p => new { p.Section, p.Slug, p.UpdatedUtc, p.CreatedUtc })
            .ToListAsync(cancellationToken);
        var list = rows.Select(r => (PageAddress.Url(r.Section, r.Slug), r.UpdatedUtc ?? (DateTime?)r.CreatedUtc)).ToList();
        if (await StoryExistsAsync(cancellationToken))
        {
            list.Insert(0, (ChurchHistory.Url, null));
        }

        return list;
    }

    private async Task<bool> StoryExistsAsync(CancellationToken cancellationToken) =>
        await db.SiteSettings.AnyAsync(s => s.FoundedYear != null || (s.HistorySummary != null && s.HistorySummary != ""), cancellationToken)
        || await db.HistoryMilestones.AnyAsync(cancellationToken)
        || await db.HistoryPeople.AnyAsync(cancellationToken);
}
