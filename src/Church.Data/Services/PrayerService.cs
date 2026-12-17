using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record PrayerCard(
    int Id,
    string? Subject,
    string Body,
    PrayerAudience Audience,
    bool ShowName,
    string SubmittedByUserId,
    string SubmittedByName,
    bool IsAnswered,
    DateTime CreatedUtc,
    byte[] RowVersion);

/// <summary>
/// Prayer requests from members. Church requests are listed for every member; pastor-only requests
/// are listed for the pastor and, for each writer, their own.
/// </summary>
public sealed class PrayerService(ChurchDbContext db, ContentStore store)
{
    public const int PageSize = 20;

    /// <summary>Requests of one audience, open ones first, newest first.</summary>
    public async Task<PagedResult<PrayerCard>> ListAsync(
        PrayerAudience audience, string viewerId, bool viewerIsPastor, int page, CancellationToken cancellationToken)
    {
        (page, var pageSize) = Paging.Clamp(page, PageSize);
        var query = db.PrayerRequests.AsNoTracking().Where(p => p.Audience == audience);
        if (audience == PrayerAudience.PastorOnly && !viewerIsPastor)
        {
            query = query.Where(p => p.SubmittedByUserId == viewerId);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(p => p.IsAnswered).ThenByDescending(p => p.CreatedUtc).ThenByDescending(p => p.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new PrayerCard(
                p.Id, p.Subject, p.Body, p.Audience, p.ShowName, p.SubmittedByUserId, p.SubmittedByName, p.IsAnswered, p.CreatedUtc, p.RowVersion))
            .ToListAsync(cancellationToken);
        return new PagedResult<PrayerCard>(items, page, pageSize, total);
    }

    public Task<PrayerRequest?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.PrayerRequests.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<CreateOutcome> CreateAsync(PrayerRequest request, CancellationToken cancellationToken) =>
        store.CreateAsync(request, ImageChange.Keep, null, cancellationToken);

    public Task<SaveOutcome<PrayerRequest>> UpdateAsync(
        int id, byte[] rowVersion, Action<PrayerRequest> apply, CancellationToken cancellationToken) =>
        store.UpdateAsync(id, rowVersion, apply, ImageChange.Keep, null, cancellationToken);

    public Task<SaveOutcome<PrayerRequest>> DeleteAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        store.DeleteAsync<PrayerRequest>(id, rowVersion, cancellationToken);
}
