using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

/// <summary>One person in the members' directory. Phone and email are null unless the person chose to show them.</summary>
public sealed record DirectoryEntry(string Id, string FirstName, string LastName, string? Phone, string? Email, bool HasPhoto)
{
    public string Name => $"{FirstName} {LastName}".Trim();

    public string Initials => SickList.Initials(Name);
}

/// <summary>The opt-in members' directory: approved accounts that chose to be listed.</summary>
public sealed class DirectoryService(ChurchDbContext db)
{
    public const int PageSize = 24;

    public async Task<PagedResult<DirectoryEntry>> SearchAsync(string? search, int page, CancellationToken cancellationToken)
    {
        (page, var pageSize) = Paging.Clamp(page, PageSize);
        var query = db.Users.AsNoTracking()
            .Where(u => u.ApprovalStatus == ApprovalStatus.Approved && u.ListInDirectory);

        foreach (var term in (search ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(4))
        {
            query = query.Where(u => u.FirstName.Contains(term) || u.LastName.Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(u => u.LastName).ThenBy(u => u.FirstName).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new DirectoryEntry(
                u.Id,
                u.FirstName,
                u.LastName,
                u.DirectoryShowPhone ? u.PhoneNumber : null,
                u.DirectoryShowEmail ? u.Email : null,
                u.PhotoKey != null))
            .ToListAsync(cancellationToken);
        return new PagedResult<DirectoryEntry>(items, page, pageSize, total);
    }
}
