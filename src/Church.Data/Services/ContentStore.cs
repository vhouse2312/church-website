using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

/// <summary>
/// Create, update and delete for leader-edited content (news, events, verses), with the same rules
/// everywhere: double submits return the first record, stale edits are reported as conflicts with
/// the other person's name, and card images are written before the save and cleaned up after it.
/// </summary>
public sealed class ContentStore(ChurchDbContext db, ICurrentUser currentUser, TimeProvider clock, IImageStore images)
{
    public const string DeletedMessage = "This item no longer exists. Someone may have deleted it.";

    public async Task<CreateOutcome> CreateAsync<T>(
        T entity, ImageChange image, string? duplicateMessage, CancellationToken cancellationToken)
        where T : EditableContent
    {
        if (entity.RequestId != Guid.Empty && await IdForRequestAsync<T>(entity.RequestId, cancellationToken) is { } existing)
        {
            return new CreateOutcome(existing, AlreadyExisted: true, null);
        }

        if (entity.RequestId == Guid.Empty)
        {
            entity.RequestId = Guid.NewGuid();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        entity.CreatedUtc = now;
        entity.CreatedByName = currentUser.UserName;
        entity.UpdatedUtc = now;
        entity.UpdatedByName = currentUser.UserName;
        var written = await ApplyImageAsync(entity, image, cancellationToken);

        db.Set<T>().Add(entity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            DeleteImage(written);
            if (await IdForRequestAsync<T>(entity.RequestId, cancellationToken) is { } first)
            {
                return new CreateOutcome(first, AlreadyExisted: true, null);
            }

            return new CreateOutcome(0, false, duplicateMessage ?? "This already exists.");
        }

        return new CreateOutcome(entity.Id, false, null);
    }

    public async Task<SaveOutcome<T>> UpdateAsync<T>(
        int id, byte[] rowVersion, Action<T> apply, ImageChange image, string? duplicateMessage, CancellationToken cancellationToken)
        where T : EditableContent
    {
        var entity = await db.Set<T>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entity is null)
        {
            return SaveOutcome<T>.Failed(DeletedMessage);
        }

        db.Entry(entity).Property(e => e.RowVersion).OriginalValue = rowVersion;
        var oldImage = (entity as IHasCardImage)?.ImageKey;
        apply(entity);
        entity.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        entity.UpdatedByName = currentUser.UserName;
        var written = await ApplyImageAsync(entity, image, cancellationToken);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            DeleteImage(written);
            if (image.Kind == ImageChangeKind.Keep && await AlreadySavedAsync(id, apply, cancellationToken))
            {
                // The same form was sent twice (or someone saved identical values): nothing would be lost.
                return SaveOutcome<T>.Success();
            }

            return await ConflictAsync<T>(id, cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            db.ChangeTracker.Clear();
            DeleteImage(written);
            return SaveOutcome<T>.Failed(duplicateMessage ?? "This already exists.");
        }

        if (oldImage is not null && oldImage != (entity as IHasCardImage)?.ImageKey)
        {
            DeleteImage(oldImage);
        }

        return SaveOutcome<T>.Success();
    }

    public async Task<SaveOutcome<T>> DeleteAsync<T>(int id, byte[] rowVersion, CancellationToken cancellationToken)
        where T : EditableContent
    {
        var entity = await db.Set<T>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        if (entity is null)
        {
            return SaveOutcome<T>.Success();
        }

        db.Entry(entity).Property(e => e.RowVersion).OriginalValue = rowVersion;
        db.Set<T>().Remove(entity);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return await ConflictAsync<T>(id, cancellationToken);
        }

        DeleteImage((entity as IHasCardImage)?.ImageKey);
        return SaveOutcome<T>.Success();
    }

    /// <summary>
    /// True when the stored record already holds exactly what <paramref name="apply"/> would write,
    /// e.g. the second of two identical submits. Leaves the change tracker clear either way.
    /// </summary>
    private async Task<bool> AlreadySavedAsync<T>(int id, Action<T> apply, CancellationToken cancellationToken)
        where T : EditableContent
    {
        db.ChangeTracker.Clear();
        var fresh = await db.Set<T>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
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

    private async Task<SaveOutcome<T>> ConflictAsync<T>(int id, CancellationToken cancellationToken)
        where T : EditableContent
    {
        db.ChangeTracker.Clear();
        var current = await db.Set<T>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);
        return current is null
            ? SaveOutcome<T>.Failed(DeletedMessage)
            : SaveOutcome<T>.Conflicted(current, new ConflictInfo(current.UpdatedByName ?? "another user", current.UpdatedUtc));
    }

    private Task<int?> IdForRequestAsync<T>(Guid requestId, CancellationToken cancellationToken)
        where T : EditableContent =>
        db.Set<T>().AsNoTracking().Where(e => e.RequestId == requestId).Select(e => (int?)e.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Writes a replacement image and points the entity at it. Returns the new key (to clean up on failure).</summary>
    private async Task<string?> ApplyImageAsync(EditableContent entity, ImageChange image, CancellationToken cancellationToken)
    {
        if (entity is not IHasCardImage card)
        {
            return null;
        }

        switch (image.Kind)
        {
            case ImageChangeKind.Remove:
                card.ImageKey = null;
                card.ImageAlt = null;
                return null;
            case ImageChangeKind.Replace when image.Webp is { } webp:
                var key = FileSystemImageStore.NewKey();
                await images.SaveAsync(key, webp, cancellationToken);
                card.ImageKey = key;
                return key;
            default:
                return null;
        }
    }

    private void DeleteImage(string? key)
    {
        if (key is not null)
        {
            images.Delete(key);
        }
    }
}
