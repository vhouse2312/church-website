using System.Globalization;
using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Church.Data.Auditing;

/// <summary>
/// Writes one <see cref="AuditEntry"/> per changed field of every <see cref="IAuditable"/> entity,
/// in the same SaveChanges (and so the same transaction) as the change itself.
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUser currentUser, TimeProvider timeProvider) : SaveChangesInterceptor
{
    public const string CreatedField = "(created)";
    public const string DeletedField = "(deleted)";

    /// <summary>Bookkeeping and secret fields that are never audited.</summary>
    private static readonly HashSet<string> IgnoredProperties = new(StringComparer.Ordinal)
    {
        nameof(ApplicationUser.PasswordHash),
        nameof(ApplicationUser.SecurityStamp),
        nameof(ApplicationUser.ConcurrencyStamp),
        nameof(ApplicationUser.NormalizedEmail),
        nameof(ApplicationUser.NormalizedUserName),
        nameof(ApplicationUser.AccessFailedCount),
        nameof(ApplicationUser.LockoutEnd),
        nameof(ApplicationUser.RowVersion),
        nameof(SiteSettings.UpdatedUtc),
        nameof(SiteSettings.UpdatedByUserId),
        nameof(SiteSettings.UpdatedByName),
    };

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        AddAuditEntries(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        AddAuditEntries(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void AddAuditEntries(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        context.ChangeTracker.DetectChanges();
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var entries = context.ChangeTracker.Entries()
            .Where(e => e.Entity is IAuditable && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in entries)
        {
            var type = entry.Metadata.ClrType.Name;
            var key = KeyOf(entry);
            switch (entry.State)
            {
                case EntityState.Added:
                    context.Add(NewEntry(now, type, key, CreatedField, null, null));
                    break;
                case EntityState.Deleted:
                    context.Add(NewEntry(now, type, key, DeletedField, null, null));
                    break;
                default:
                    foreach (var property in entry.Properties)
                    {
                        if (!property.IsModified || IgnoredProperties.Contains(property.Metadata.Name)
                            || property.Metadata.ClrType == typeof(byte[]))
                        {
                            continue;
                        }

                        var oldValue = Format(property.OriginalValue);
                        var newValue = Format(property.CurrentValue);
                        if (!string.Equals(oldValue, newValue, StringComparison.Ordinal))
                        {
                            context.Add(NewEntry(now, type, key, property.Metadata.Name, oldValue, newValue));
                        }
                    }

                    break;
            }
        }
    }

    private AuditEntry NewEntry(DateTime now, string type, string key, string field, string? oldValue, string? newValue) => new()
    {
        UtcTime = now,
        UserId = currentUser.UserId,
        UserName = currentUser.UserName,
        EntityType = type,
        EntityKey = key,
        Field = field,
        OldValue = oldValue,
        NewValue = newValue,
    };

    private static string KeyOf(EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey();
        if (key is null)
        {
            return "";
        }

        return string.Join(",", key.Properties.Select(p =>
        {
            var property = entry.Property(p.Name);
            return property.IsTemporary ? "(new)" : Format(property.CurrentValue) ?? "";
        }));
    }

    internal static string? Format(object? value) => value switch
    {
        null => null,
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}
