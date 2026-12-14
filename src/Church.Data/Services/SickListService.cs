using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

/// <summary>A card on the members-only list. <see cref="PhotoUserId"/> is set only when the linked account has an approved photo.</summary>
public sealed record SickListCard(int Id, string PersonName, SickListKind Kind, string? SendCardsTo, string? Note, string? PhotoUserId, DateTime? UpdatedUtc)
{
    public string Initials => SickList.Initials(PersonName);
}

public sealed record SickListRow(int Id, string PersonName, SickListKind Kind, DateOnly ReviewOn, bool IsActive, bool HasAccount, DateTime? UpdatedUtc);

public sealed record MemberChoice(string Id, string Name);

public sealed class SickListService(ChurchDbContext db, ContentStore store)
{
    public static string DuplicateMessage(string name) => $"{name} is already on the list. Edit that entry instead.";

    /// <summary>Active entries for members, sick first then shut-in, by name.</summary>
    public async Task<IReadOnlyList<SickListCard>> ActiveAsync(CancellationToken cancellationToken) =>
        await (from e in db.SickListEntries.AsNoTracking()
               where e.IsActive
               join u in db.Users.AsNoTracking() on e.UserId equals u.Id into linked
               from u in linked.DefaultIfEmpty()
               orderby e.Kind, e.PersonName
               select new SickListCard(
                   e.Id, e.PersonName, e.Kind, e.SendCardsTo, e.Note,
                   u != null && u.PhotoKey != null && u.ApprovalStatus == ApprovalStatus.Approved ? u.Id : null,
                   e.UpdatedUtc))
            .ToListAsync(cancellationToken);

    /// <summary>Leaders' list: active entries (review date first), or removed ones (newest first).</summary>
    public async Task<PagedResult<SickListRow>> ForLeadersAsync(bool active, int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var query = db.SickListEntries.AsNoTracking().Where(e => e.IsActive == active);
        var total = await query.CountAsync(cancellationToken);
        var ordered = active
            ? query.OrderBy(e => e.ReviewOn).ThenBy(e => e.PersonName)
            : query.OrderByDescending(e => e.UpdatedUtc).ThenBy(e => e.PersonName);
        var items = await ordered.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(e => new SickListRow(e.Id, e.PersonName, e.Kind, e.ReviewOn, e.IsActive, e.UserId != null, e.UpdatedUtc))
            .ToListAsync(cancellationToken);
        return new PagedResult<SickListRow>(items, page, pageSize, total);
    }

    public Task<int> ReviewDueCountAsync(DateOnly today, CancellationToken cancellationToken) =>
        db.SickListEntries.CountAsync(e => e.IsActive && e.ReviewOn <= today, cancellationToken);

    public Task<SickListEntry?> GetForEditAsync(int id, CancellationToken cancellationToken) =>
        db.SickListEntries.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    /// <summary>Approved accounts a leader can link an entry to (for the profile photo).</summary>
    public async Task<IReadOnlyList<MemberChoice>> MemberChoicesAsync(CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(u => u.ApprovalStatus == ApprovalStatus.Approved)
            .OrderBy(u => u.LastName).ThenBy(u => u.FirstName)
            .Select(u => new MemberChoice(u.Id, (u.FirstName + " " + u.LastName).Trim()))
            .ToListAsync(cancellationToken);

    public Task<bool> UserExistsAsync(string userId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Id == userId, cancellationToken);

    public Task<CreateOutcome> CreateAsync(SickListEntry entry, CancellationToken cancellationToken)
    {
        entry.IsActive = true;
        entry.PersonKey = SickList.PersonKey(entry.UserId, entry.PersonName);
        return store.CreateAsync(entry, ImageChange.Keep, DuplicateMessage(entry.PersonName), cancellationToken);
    }

    public async Task<SaveOutcome<SickListEntry>> UpdateAsync(
        int id, byte[] rowVersion, Action<SickListEntry> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-person";
        var name = "This person";
        var outcome = await store.UpdateAsync<SickListEntry>(
            id,
            rowVersion,
            e =>
            {
                apply(e);
                e.PersonKey = SickList.PersonKey(e.UserId, e.PersonName);
                name = e.PersonName;
            },
            ImageChange.Keep,
            duplicate,
            cancellationToken);
        return outcome.Errors.Contains(duplicate) ? SaveOutcome<SickListEntry>.Failed(DuplicateMessage(name)) : outcome;
    }

    public Task<SaveOutcome<SickListEntry>> DeleteAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        store.DeleteAsync<SickListEntry>(id, rowVersion, cancellationToken);
}
