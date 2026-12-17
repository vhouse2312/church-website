using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Core.Imaging;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record ProfileDetail(
    string Id, string FirstName, string LastName, string? Email, string? PhoneNumber, string? PhotoKey,
    bool ListInDirectory, bool DirectoryShowPhone, bool DirectoryShowEmail, byte[] RowVersion);

public sealed record ProfileChanges(
    string FirstName, string LastName, string? PhoneNumber, bool ListInDirectory, bool DirectoryShowPhone, bool DirectoryShowEmail);

public sealed class ProfileService(ChurchDbContext db, IPhotoStore photoStore, AuditService audit)
{
    public Task<ProfileDetail?> GetAsync(string userId, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new ProfileDetail(
                u.Id, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.PhotoKey,
                u.ListInDirectory, u.DirectoryShowPhone, u.DirectoryShowEmail, u.RowVersion))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<SaveOutcome<ProfileDetail>> UpdateAsync(
        string userId, ProfileChanges changes, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return SaveOutcome<ProfileDetail>.Failed("Your account could not be found.");
        }

        db.Entry(user).Property(u => u.RowVersion).OriginalValue = rowVersion;
        user.FirstName = changes.FirstName.Trim();
        user.LastName = changes.LastName.Trim();
        var phone = string.IsNullOrWhiteSpace(changes.PhoneNumber) ? null : changes.PhoneNumber.Trim();
        if (!string.Equals(user.PhoneNumber, phone, StringComparison.Ordinal))
        {
            user.PhoneNumber = phone;
            user.PhoneNumberConfirmed = false;
        }

        user.ListInDirectory = changes.ListInDirectory;
        user.DirectoryShowPhone = changes.ListInDirectory && changes.DirectoryShowPhone;
        user.DirectoryShowEmail = changes.ListInDirectory && changes.DirectoryShowEmail;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            var current = await GetAsync(userId, cancellationToken);
            if (current is null)
            {
                return SaveOutcome<ProfileDetail>.Failed("Your account could not be found.");
            }

            if (current.FirstName == user.FirstName && current.LastName == user.LastName && current.PhoneNumber == user.PhoneNumber
                && current.ListInDirectory == user.ListInDirectory && current.DirectoryShowPhone == user.DirectoryShowPhone
                && current.DirectoryShowEmail == user.DirectoryShowEmail)
            {
                // The same form was sent twice: the profile already holds these values.
                return SaveOutcome<ProfileDetail>.Success();
            }

            var info = await audit.LastWriterAsync(nameof(ApplicationUser), userId, cancellationToken);
            return SaveOutcome<ProfileDetail>.Conflicted(current, info);
        }

        return SaveOutcome<ProfileDetail>.Success();
    }

    /// <summary>Stores a processed photo and swaps it in. The old files are deleted after the database update.</summary>
    public async Task SetPhotoAsync(string userId, ProcessedPhoto photo, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        var newKey = Guid.NewGuid().ToString("N");
        await photoStore.SaveAsync(newKey, photo.Full, photo.Thumbnail, cancellationToken);

        var oldKey = user.PhotoKey;
        user.PhotoKey = newKey;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            photoStore.Delete(newKey);
            throw;
        }

        if (oldKey is not null)
        {
            photoStore.Delete(oldKey);
        }
    }

    public async Task RemovePhotoAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        if (user.PhotoKey is null)
        {
            return;
        }

        var oldKey = user.PhotoKey;
        user.PhotoKey = null;
        await db.SaveChangesAsync(cancellationToken);
        photoStore.Delete(oldKey);
    }

    /// <summary>
    /// The photo key a viewer may see, or null. Own photo: always. Others: viewer must be a member
    /// (or manage users), and a not-yet-approved guest's photo is hidden from everyone but leaders.
    /// </summary>
    public async Task<string?> VisiblePhotoKeyAsync(
        string targetId, string viewerId, bool viewerIsMember, bool viewerManagesUsers, CancellationToken cancellationToken)
    {
        var target = await db.Users.AsNoTracking()
            .Where(u => u.Id == targetId)
            .Select(u => new { u.PhotoKey, u.ApprovalStatus })
            .SingleOrDefaultAsync(cancellationToken);
        if (target?.PhotoKey is null)
        {
            return null;
        }

        if (targetId == viewerId || viewerManagesUsers)
        {
            return target.PhotoKey;
        }

        return viewerIsMember && target.ApprovalStatus == ApprovalStatus.Approved ? target.PhotoKey : null;
    }
}
