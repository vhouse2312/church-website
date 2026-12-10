using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record NewsCard(
    int Id, string Title, string Excerpt, bool IsPinned, bool IsDraft, ContentVisibility Visibility,
    DateTime PublishUtc, DateTime? ExpireUtc, string? ImageKey, string? ImageAlt);

public sealed record NewsDetail(
    int Id, string Title, string? Summary, string Body, bool IsPinned, bool IsDraft, ContentVisibility Visibility,
    DateTime PublishUtc, DateTime? ExpireUtc, string? ImageKey, string? ImageAlt)
{
    public bool IsLive(DateTime nowUtc) => !IsDraft && PublishUtc <= nowUtc && (ExpireUtc is null || ExpireUtc > nowUtc);
}

public sealed class NewsQueries(ChurchDbContext db, TimeProvider clock)
{
    /// <summary>Published, current posts the viewer may see: pinned first, newest next.</summary>
    public async Task<PagedResult<NewsCard>> PublishedAsync(bool includeMembers, int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var query = Live(includeMembers);
        var total = await query.CountAsync(cancellationToken);
        var items = await Cards(query.OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.PublishUtc).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize).Take(pageSize), cancellationToken);
        return new PagedResult<NewsCard>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<NewsCard>> LatestAsync(bool includeMembers, int count, CancellationToken cancellationToken) =>
        await Cards(Live(includeMembers).OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.PublishUtc).Take(count), cancellationToken);

    /// <summary>All posts (drafts, scheduled, expired) for leaders.</summary>
    public async Task<PagedResult<NewsCard>> AllAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var query = db.NewsPosts.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await Cards(query.OrderByDescending(n => n.PublishUtc).ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize).Take(pageSize), cancellationToken);
        return new PagedResult<NewsCard>(items, page, pageSize, total);
    }

    public Task<NewsDetail?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.NewsPosts.AsNoTracking().Where(n => n.Id == id)
            .Select(n => new NewsDetail(n.Id, n.Title, n.Summary, n.Body, n.IsPinned, n.IsDraft, n.Visibility, n.PublishUtc, n.ExpireUtc, n.ImageKey, n.ImageAlt))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<NewsPost?> GetForEditAsync(int id, CancellationToken cancellationToken) =>
        db.NewsPosts.AsNoTracking().SingleOrDefaultAsync(n => n.Id == id, cancellationToken);

    private IQueryable<NewsPost> Live(bool includeMembers)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return db.NewsPosts.AsNoTracking().Where(n =>
            !n.IsDraft && n.PublishUtc <= now && (n.ExpireUtc == null || n.ExpireUtc > now)
            && (includeMembers || n.Visibility == ContentVisibility.Public));
    }

    private static async Task<List<NewsCard>> Cards(IQueryable<NewsPost> query, CancellationToken cancellationToken)
    {
        var rows = await query
            .Select(n => new { n.Id, n.Title, n.Summary, Lead = n.Body, n.IsPinned, n.IsDraft, n.Visibility, n.PublishUtc, n.ExpireUtc, n.ImageKey, n.ImageAlt })
            .ToListAsync(cancellationToken);
        return rows.Select(n => new NewsCard(
            n.Id, n.Title, string.IsNullOrWhiteSpace(n.Summary) ? TextFormatter.Excerpt(n.Lead) : n.Summary,
            n.IsPinned, n.IsDraft, n.Visibility, n.PublishUtc, n.ExpireUtc, n.ImageKey, n.ImageAlt)).ToList();
    }
}

public sealed record EventOccurrence(
    int Id, string Title, string? Location, DateTime StartLocal, DateTime EndLocal, bool AllDay,
    ContentVisibility Visibility, EventRecurrence Recurrence, string? ImageKey, string? ImageAlt)
{
    public DateOnly Date => DateOnly.FromDateTime(StartLocal);
}

public sealed record EventListItem(
    int Id, string Title, DateTime StartUtc, bool AllDay, EventRecurrence Recurrence, DateOnly? RepeatUntil, ContentVisibility Visibility, string Schedule);

public sealed class EventQueries(ChurchDbContext db)
{
    /// <summary>Every occurrence the viewer may see with a date in [from, toExclusive), in church time.</summary>
    public async Task<IReadOnlyList<EventOccurrence>> OccurrencesAsync(
        DateOnly from, DateOnly toExclusive, TimeZoneInfo zone, bool includeMembers, CancellationToken cancellationToken)
    {
        var fromUtc = ChurchTime.ToUtc(from.ToDateTime(TimeOnly.MinValue), zone).AddDays(-1);
        var toUtc = ChurchTime.ToUtc(toExclusive.ToDateTime(TimeOnly.MinValue), zone).AddDays(1);
        var events = await db.ChurchEvents.AsNoTracking()
            .Where(e => (includeMembers || e.Visibility == ContentVisibility.Public)
                && e.StartUtc < toUtc
                && (e.Recurrence != EventRecurrence.None || e.StartUtc >= fromUtc)
                && (e.RepeatUntil == null || e.RepeatUntil >= from))
            .Select(e => new { e.Id, e.Title, e.Location, e.StartUtc, e.DurationMinutes, e.AllDay, e.Recurrence, e.RepeatUntil, e.Visibility, e.ImageKey, e.ImageAlt })
            .ToListAsync(cancellationToken);

        return events
            .SelectMany(e => EventSchedule.StartsBetween(Pattern(e.StartUtc, e.DurationMinutes, e.AllDay, e.Recurrence, e.RepeatUntil, zone), from, toExclusive)
                .Select(start => new EventOccurrence(
                    e.Id, e.Title, e.Location, start, start.AddMinutes(e.DurationMinutes), e.AllDay,
                    e.Visibility, e.Recurrence, e.ImageKey, e.ImageAlt)))
            .OrderBy(o => o.Date).ThenByDescending(o => o.AllDay).ThenBy(o => o.StartLocal).ThenBy(o => o.Title)
            .ToList();
    }

    public async Task<PagedResult<EventListItem>> AllAsync(TimeZoneInfo zone, int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var query = db.ChurchEvents.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(e => e.StartUtc).ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new { e.Id, e.Title, e.StartUtc, e.DurationMinutes, e.AllDay, e.Recurrence, e.RepeatUntil, e.Visibility })
            .ToListAsync(cancellationToken);
        var items = rows.Select(e => new EventListItem(
            e.Id, e.Title, e.StartUtc, e.AllDay, e.Recurrence, e.RepeatUntil, e.Visibility,
            EventSchedule.Describe(Pattern(e.StartUtc, e.DurationMinutes, e.AllDay, e.Recurrence, e.RepeatUntil, zone)))).ToList();
        return new PagedResult<EventListItem>(items, page, pageSize, total);
    }

    public Task<ChurchEvent?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.ChurchEvents.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public static EventPattern Pattern(ChurchEvent e, TimeZoneInfo zone) =>
        Pattern(e.StartUtc, e.DurationMinutes, e.AllDay, e.Recurrence, e.RepeatUntil, zone);

    private static EventPattern Pattern(DateTime startUtc, int duration, bool allDay, EventRecurrence recurrence, DateOnly? until, TimeZoneInfo zone) =>
        new(ChurchTime.ToLocal(startUtc, zone), duration, allDay, recurrence, until);
}

public sealed record VerseOfThePeriod(string Reference, string Text, bool Scheduled);

public sealed record ScheduledVerseItem(int Id, DateOnly StartDate, string Reference, string Text);

public sealed class ScriptureQueries(ChurchDbContext db)
{
    /// <summary>
    /// The verse for today: the most recent scheduled verse still inside its day (or week), otherwise
    /// the built-in rotation.
    /// </summary>
    public async Task<VerseOfThePeriod> CurrentAsync(DateOnly today, ScriptureMode mode, CancellationToken cancellationToken)
    {
        var earliest = today.AddDays(1 - ScriptureRotation.PeriodDays(mode));
        var scheduled = await db.ScriptureVerses.AsNoTracking()
            .Where(v => v.StartDate <= today && v.StartDate >= earliest)
            .OrderByDescending(v => v.StartDate)
            .Select(v => new { v.Reference, v.Text })
            .FirstOrDefaultAsync(cancellationToken);
        if (scheduled is not null)
        {
            return new VerseOfThePeriod(scheduled.Reference, scheduled.Text, true);
        }

        var verse = ScriptureRotation.Pick(today, mode);
        return new VerseOfThePeriod(verse.Reference, verse.Text, false);
    }

    /// <summary>Scheduled verses, latest date first.</summary>
    public async Task<PagedResult<ScheduledVerseItem>> AllAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var query = db.ScriptureVerses.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(v => v.StartDate)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(v => new ScheduledVerseItem(v.Id, v.StartDate, v.Reference, v.Text))
            .ToListAsync(cancellationToken);
        return new PagedResult<ScheduledVerseItem>(items, page, pageSize, total);
    }

    public Task<ScriptureVerse?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.ScriptureVerses.AsNoTracking().SingleOrDefaultAsync(v => v.Id == id, cancellationToken);
}
