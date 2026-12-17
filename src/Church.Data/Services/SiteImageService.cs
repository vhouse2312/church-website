using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Core.Imaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Church.Data.Services;

public sealed record SiteImageInfo(int Id, string SlotKey, string FileKey, string? AltText, DateTime? UpdatedUtc, string? UpdatedByName, byte[] RowVersion);

/// <summary>Uploaded site-wide images by slot. Slots without an upload use the SVG placeholder.</summary>
public sealed class SlotImageMap(IReadOnlyDictionary<string, SiteImageInfo> images)
{
    public bool Has(ImageSlot slot) => images.ContainsKey(slot.Key);

    public string Url(ImageSlot slot) =>
        images.TryGetValue(slot.Key, out var image) ? ContentImages.Url(image.FileKey) : $"/placeholder/{slot.Key}.svg";

    public string? Alt(ImageSlot slot) => images.TryGetValue(slot.Key, out var image) ? image.AltText : null;

    public SiteImageInfo? Info(ImageSlot slot) => images.TryGetValue(slot.Key, out var image) ? image : null;

    /// <summary>A content item's own image, else the site's default card image, else the placeholder.</summary>
    public string CardUrl(string? itemImageKey) =>
        itemImageKey is not null ? ContentImages.Url(itemImageKey) : Url(ImageSlots.Card);
}

public sealed class SiteImageService(
    ChurchDbContext db,
    IImageStore store,
    IMemoryCache cache,
    ICurrentUser currentUser,
    TimeProvider clock)
{
    private const string CacheKey = "site-images";

    public async Task<SlotImageMap> GetMapAsync(CancellationToken cancellationToken)
    {
        if (!cache.TryGetValue(CacheKey, out SlotImageMap? map) || map is null)
        {
            var rows = await Query(db.SiteImages).ToListAsync(cancellationToken);
            map = new SlotImageMap(rows.ToDictionary(r => r.SlotKey, StringComparer.OrdinalIgnoreCase));
            cache.Set(CacheKey, map, TimeSpan.FromMinutes(10));
        }

        return map;
    }

    public Task<SiteImageInfo?> GetAsync(string slotKey, CancellationToken cancellationToken) =>
        Query(db.SiteImages.Where(i => i.SlotKey == slotKey)).SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Saves alt text and (when <paramref name="webp"/> is given) a new image for a slot. An empty
    /// <paramref name="rowVersion"/> means "the slot had no image when the form was shown".
    /// </summary>
    public async Task<SaveOutcome<SiteImageInfo>> SaveAsync(
        ImageSlot slot, byte[]? webp, string? altText, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var image = await db.SiteImages.SingleOrDefaultAsync(i => i.SlotKey == slot.Key, cancellationToken);
        if (image is null && webp is null)
        {
            return SaveOutcome<SiteImageInfo>.Failed("Choose an image to upload.");
        }

        if (image is null && rowVersion.Length > 0)
        {
            return SaveOutcome<SiteImageInfo>.Failed("Someone removed this image while you were editing. Upload it again.");
        }

        string? newKey = null;
        if (webp is not null)
        {
            newKey = FileSystemImageStore.NewKey();
            await store.SaveAsync(newKey, webp, cancellationToken);
        }

        var oldKey = image?.FileKey;
        if (image is null)
        {
            image = new SiteImage { SlotKey = slot.Key };
            db.SiteImages.Add(image);
        }
        else
        {
            db.Entry(image).Property(i => i.RowVersion).OriginalValue = rowVersion;
        }

        image.FileKey = newKey ?? image.FileKey;
        image.AltText = string.IsNullOrWhiteSpace(altText) ? null : altText.Trim();
        image.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        image.UpdatedByName = currentUser.UserName;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || (ex is DbUpdateException && DbErrors.IsUniqueViolation(ex)))
        {
            db.ChangeTracker.Clear();
            if (newKey is not null)
            {
                store.Delete(newKey);
            }

            var current = await GetAsync(slot.Key, cancellationToken);
            if (webp is null && current is not null && current.AltText == image.AltText)
            {
                // Only the description was saved, and it already has this value (e.g. the form was sent twice).
                return SaveOutcome<SiteImageInfo>.Success();
            }

            return current is null
                ? SaveOutcome<SiteImageInfo>.Failed("Someone removed this image while you were editing. Upload it again.")
                : SaveOutcome<SiteImageInfo>.Conflicted(current, new ConflictInfo(current.UpdatedByName ?? "another user", current.UpdatedUtc));
        }

        if (oldKey is not null && newKey is not null)
        {
            store.Delete(oldKey);
        }

        cache.Remove(CacheKey);
        return SaveOutcome<SiteImageInfo>.Success();
    }

    public async Task RemoveAsync(ImageSlot slot, CancellationToken cancellationToken)
    {
        var image = await db.SiteImages.SingleOrDefaultAsync(i => i.SlotKey == slot.Key, cancellationToken);
        if (image is null)
        {
            return;
        }

        db.SiteImages.Remove(image);
        await db.SaveChangesAsync(cancellationToken);
        store.Delete(image.FileKey);
        cache.Remove(CacheKey);
    }

    // Filter before projecting: SQL Server cannot translate a filter on the projected record.
    private static IQueryable<SiteImageInfo> Query(IQueryable<SiteImage> images) =>
        images.AsNoTracking()
            .Select(i => new SiteImageInfo(i.Id, i.SlotKey, i.FileKey, i.AltText, i.UpdatedUtc, i.UpdatedByName, i.RowVersion));
}
