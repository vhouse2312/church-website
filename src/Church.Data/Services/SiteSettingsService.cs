using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Church.Data.Services;

public sealed class SiteSettingsService(
    ChurchDbContext db,
    IMemoryCache cache,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    private const string CacheKey = "site-settings";

    /// <summary>Read-only settings for layout and pages (cached; treat as immutable).</summary>
    public async Task<SiteSettings> GetAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(CacheKey, out SiteSettings? cached) && cached is not null)
        {
            return cached;
        }

        var settings = await LoadAsync(cancellationToken) ?? new SiteSettings();
        cache.Set(CacheKey, settings, TimeSpan.FromMinutes(10));
        return settings;
    }

    /// <summary>Fresh copy for the edit form (never cached).</summary>
    public async Task<SiteSettings> GetForEditAsync(CancellationToken cancellationToken) =>
        await LoadAsync(cancellationToken) ?? new SiteSettings();

    /// <summary>
    /// Applies <paramref name="apply"/> to the stored row, checking <paramref name="rowVersion"/> so a
    /// concurrent edit is never overwritten silently.
    /// </summary>
    public async Task<SaveOutcome<SiteSettings>> SaveAsync(
        Action<SiteSettings> apply, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var settings = await db.SiteSettings.SingleOrDefaultAsync(s => s.Id == SiteSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = new SiteSettings();
            db.SiteSettings.Add(settings);
        }
        else
        {
            db.Entry(settings).Property(s => s.RowVersion).OriginalValue = rowVersion;
        }

        apply(settings);
        settings.UpdatedUtc = timeProvider.GetUtcNow().UtcDateTime;
        settings.UpdatedByUserId = currentUser.UserId;
        settings.UpdatedByName = currentUser.UserName;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            if (await AlreadySavedAsync(apply, cancellationToken))
            {
                // The same form was sent twice (or someone saved identical values): nothing would be lost.
                cache.Remove(CacheKey);
                return SaveOutcome<SiteSettings>.Success();
            }

            var current = await LoadAsync(cancellationToken) ?? new SiteSettings();
            return SaveOutcome<SiteSettings>.Conflicted(current, new ConflictInfo(current.UpdatedByName ?? "another user", current.UpdatedUtc));
        }

        cache.Remove(CacheKey);
        return SaveOutcome<SiteSettings>.Success();
    }

    /// <summary>True when the stored settings already hold exactly what <paramref name="apply"/> would write.</summary>
    private async Task<bool> AlreadySavedAsync(Action<SiteSettings> apply, CancellationToken cancellationToken)
    {
        var fresh = await db.SiteSettings.SingleOrDefaultAsync(s => s.Id == SiteSettings.SingletonId, cancellationToken);
        if (fresh is null)
        {
            return false;
        }

        apply(fresh);
        db.ChangeTracker.DetectChanges();
        var unchanged = !db.Entry(fresh).Properties.Any(p => p.IsModified);
        db.ChangeTracker.Clear();
        return unchanged;
    }

    private Task<SiteSettings?> LoadAsync(CancellationToken cancellationToken) =>
        db.SiteSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Id == SiteSettings.SingletonId, cancellationToken);
}
