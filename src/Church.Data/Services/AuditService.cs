using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record FieldLastChange(DateTime UtcTime, string? UserName);

public sealed record AuditRow(long Id, DateTime UtcTime, string? UserName, string EntityType, string EntityKey, string Field, string? OldValue, string? NewValue);

public sealed record AuditQuery(string? EntityType, string? EntityKey, string? UserName, int Page = 1, int PageSize = 50);

public sealed class AuditService(ChurchDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
{
    /// <summary>Adds an event entry (e.g. a role change). Saved with the caller's next SaveChanges.</summary>
    public void Record(string entityType, string entityKey, string field, string? oldValue, string? newValue) =>
        db.AuditEntries.Add(new AuditEntry
        {
            UtcTime = timeProvider.GetUtcNow().UtcDateTime,
            UserId = currentUser.UserId,
            UserName = currentUser.UserName ?? "System",
            EntityType = entityType,
            EntityKey = entityKey,
            Field = field,
            OldValue = oldValue,
            NewValue = newValue,
        });

    /// <summary>Latest change per field, for "Last changed &lt;date&gt; by &lt;user&gt;" tooltips.</summary>
    public async Task<IReadOnlyDictionary<string, FieldLastChange>> LastChangesAsync(
        string entityType, string entityKey, CancellationToken cancellationToken)
    {
        var rows = await db.AuditEntries.AsNoTracking()
            .Where(a => a.EntityType == entityType && a.EntityKey == entityKey)
            .GroupBy(a => a.Field)
            .Select(g => g.OrderByDescending(a => a.UtcTime)
                .Select(a => new { a.Field, a.UtcTime, a.UserName })
                .First())
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.Field, r => new FieldLastChange(r.UtcTime, r.UserName), StringComparer.Ordinal);
    }

    public async Task<ConflictInfo> LastWriterAsync(string entityType, string entityKey, CancellationToken cancellationToken)
    {
        var last = await db.AuditEntries.AsNoTracking()
            .Where(a => a.EntityType == entityType && a.EntityKey == entityKey)
            .OrderByDescending(a => a.UtcTime)
            .Select(a => new { a.UserName, a.UtcTime })
            .FirstOrDefaultAsync(cancellationToken);

        return new ConflictInfo(last?.UserName ?? "another user", last?.UtcTime);
    }

    public async Task<PagedResult<AuditRow>> SearchAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        var (page, pageSize) = Paging.Clamp(query.Page, query.PageSize);
        var entries = db.AuditEntries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.EntityType))
        {
            entries = entries.Where(a => a.EntityType == query.EntityType);
        }

        if (!string.IsNullOrWhiteSpace(query.EntityKey))
        {
            entries = entries.Where(a => a.EntityKey == query.EntityKey);
        }

        if (!string.IsNullOrWhiteSpace(query.UserName))
        {
            entries = entries.Where(a => a.UserName != null && a.UserName.Contains(query.UserName));
        }

        var total = await entries.CountAsync(cancellationToken);
        var items = await entries
            .OrderByDescending(a => a.UtcTime).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AuditRow(a.Id, a.UtcTime, a.UserName, a.EntityType, a.EntityKey, a.Field, a.OldValue, a.NewValue))
            .ToListAsync(cancellationToken);

        return new PagedResult<AuditRow>(items, page, pageSize, total);
    }

    public Task<List<string>> EntityTypesAsync(CancellationToken cancellationToken) =>
        db.AuditEntries.AsNoTracking().Select(a => a.EntityType).Distinct().OrderBy(t => t).ToListAsync(cancellationToken);
}
