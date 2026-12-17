using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

/// <summary>A gallery photo. Photos without an upload yet (sample content) show the gallery placeholder.</summary>
public sealed record GalleryCard(int Id, string? ImageKey, string? Caption, int SortOrder)
{
    public string Url => ImageKey is null ? $"/placeholder/{Church.Core.Imaging.ImageSlots.GalleryPhoto.Key}.svg" : ContentImages.Url(ImageKey);
}

/// <summary>One processed upload: the WebP bytes and an optional caption.</summary>
public sealed record GalleryUpload(byte[] Webp, string? Caption);

/// <summary>Result of a multi-photo upload. Photos already saved by an earlier submit of the same form are counted, not repeated.</summary>
public sealed record GalleryUploadOutcome(int Added, int AlreadySaved);

/// <summary>Photo gallery under the pastor section: list, multi-photo upload. Edits and deletes go through <see cref="ContentStore"/>.</summary>
public sealed class GalleryService(ChurchDbContext db, ContentStore store)
{
    /// <summary>All photos in display order (lower position first, then newest).</summary>
    public async Task<IReadOnlyList<GalleryCard>> ListAsync(CancellationToken cancellationToken) =>
        await db.GalleryPhotos.AsNoTracking()
            .OrderBy(p => p.SortOrder).ThenByDescending(p => p.CreatedUtc).ThenByDescending(p => p.Id)
            .Select(p => new GalleryCard(p.Id, p.ImageKey, p.Caption, p.SortOrder))
            .ToListAsync(cancellationToken);

    public Task<GalleryPhoto?> GetForEditAsync(int id, CancellationToken cancellationToken) =>
        db.GalleryPhotos.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    /// <summary>
    /// Saves each photo as its own gallery item. Every photo gets a request id derived from the form's
    /// one-time <paramref name="requestId"/> and its position, so submitting the same form twice adds nothing new.
    /// </summary>
    public async Task<GalleryUploadOutcome> UploadAsync(
        IReadOnlyList<GalleryUpload> photos, Guid requestId, int sortOrder, CancellationToken cancellationToken)
    {
        var added = 0;
        var already = 0;
        // Saved last to first: the list shows newest first, so the batch then reads in the order it was chosen.
        for (var i = photos.Count - 1; i >= 0; i--)
        {
            var photo = new GalleryPhoto
            {
                RequestId = ForItem(requestId, i),
                Caption = Clean(photos[i].Caption),
                SortOrder = sortOrder,
            };
            var outcome = await store.CreateAsync(photo, ImageChange.Replace(photos[i].Webp), null, cancellationToken);
            if (outcome.AlreadyExisted)
            {
                already++;
            }
            else if (outcome.Succeeded)
            {
                added++;
            }
        }

        return new GalleryUploadOutcome(added, already);
    }

    /// <summary>A stable per-item request id: the form's id with the item's position mixed into its last four bytes.</summary>
    public static Guid ForItem(Guid requestId, int index)
    {
        if (requestId == Guid.Empty)
        {
            return Guid.NewGuid();
        }

        var bytes = requestId.ToByteArray();
        var position = BitConverter.GetBytes(index);
        for (var b = 0; b < 4; b++)
        {
            bytes[12 + b] ^= position[b];
        }

        return new Guid(bytes);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
