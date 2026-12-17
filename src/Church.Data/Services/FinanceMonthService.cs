using System.Globalization;
using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record FinanceMonthRow(int Id, DateOnly Month, bool IsPublished, DateTime? RevisedUtc);

/// <summary>A month with its amounts, as stored (for the entry form and conflict messages).</summary>
public sealed record FinanceMonthDetail(
    FinanceMonth Month,
    IReadOnlyDictionary<int, FinanceAmount> Amounts,
    IReadOnlyDictionary<int, decimal> Balances)
{
    public byte[] RowVersion => Month.RowVersion;
}

/// <summary>New values for a month. Lines and balances not listed are left as they are; null clears a value.</summary>
public sealed record FinanceMonthChanges(
    string? Note,
    IReadOnlyList<FinanceAmount> Lines,
    IReadOnlyDictionary<int, decimal?> Balances);

/// <summary>
/// Months of the financial report: created as drafts (budgets carried over from the month before),
/// filled in, published to members. Every figure change is written to the audit log against the month;
/// changes after publishing mark the month "Revised".
/// </summary>
public sealed class FinanceMonthService(ChurchDbContext db, ContentStore store, AuditService audit, ICurrentUser currentUser, TimeProvider clock)
{
    public const int PageSize = 24;

    public static string DuplicateMonth(DateOnly month) => $"{FinanceRules.MonthName(month)} has already been started. Open it from the list.";

    public async Task<PagedResult<FinanceMonthRow>> ListAsync(int page, CancellationToken cancellationToken)
    {
        (page, var pageSize) = Paging.Clamp(page, PageSize);
        var query = db.FinanceMonths.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(m => m.Month).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new FinanceMonthRow(m.Id, m.Month, m.IsPublished, m.RevisedUtc))
            .ToListAsync(cancellationToken);
        return new PagedResult<FinanceMonthRow>(items, page, pageSize, total);
    }

    public Task<int?> FindAsync(DateOnly month, CancellationToken cancellationToken) =>
        db.FinanceMonths.AsNoTracking().Where(m => m.Month == month).Select(m => (int?)m.Id).FirstOrDefaultAsync(cancellationToken);

    /// <summary>Starts a draft month and copies each budget from the latest earlier month.</summary>
    public async Task<CreateOutcome> CreateAsync(DateOnly month, Guid requestId, CancellationToken cancellationToken)
    {
        month = FinanceRules.MonthOf(month);
        var created = await store.CreateAsync(new FinanceMonth { Month = month, RequestId = requestId }, ImageChange.Keep, DuplicateMonth(month), cancellationToken);
        if (!created.Succeeded || created.AlreadyExisted)
        {
            return created;
        }

        var previous = await db.FinanceMonths.AsNoTracking().Where(m => m.Month < month).OrderByDescending(m => m.Month)
            .Select(m => (int?)m.Id).FirstOrDefaultAsync(cancellationToken);
        if (previous is int previousId)
        {
            var budgets = await (from e in db.FinanceEntries.AsNoTracking()
                                 join c in db.FinanceCategories.AsNoTracking() on e.CategoryId equals c.Id
                                 where e.FinanceMonthId == previousId && e.Budget != null && c.IsActive
                                 select new { e.CategoryId, e.Budget })
                .ToListAsync(cancellationToken);
            db.FinanceEntries.AddRange(budgets.Select(b => new FinanceEntry { FinanceMonthId = created.Id, CategoryId = b.CategoryId, Budget = b.Budget }));
            await db.SaveChangesAsync(cancellationToken);
        }

        return created;
    }

    public async Task<FinanceMonthDetail?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var month = await db.FinanceMonths.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (month is null)
        {
            return null;
        }

        var amounts = await db.FinanceEntries.AsNoTracking().Where(e => e.FinanceMonthId == id)
            .Select(e => new FinanceAmount(e.CategoryId, e.Actual, e.Budget)).ToListAsync(cancellationToken);
        var balances = await db.FinanceBalances.AsNoTracking().Where(b => b.FinanceMonthId == id)
            .ToDictionaryAsync(b => b.AccountId, b => b.Balance, cancellationToken);
        return new FinanceMonthDetail(month, amounts.ToDictionary(a => a.CategoryId), balances);
    }

    public async Task<SaveOutcome<FinanceMonthDetail>> SaveAsync(
        int id, byte[] rowVersion, FinanceMonthChanges changes, CancellationToken cancellationToken)
    {
        var month = await db.FinanceMonths.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (month is null)
        {
            return SaveOutcome<FinanceMonthDetail>.Failed(ContentStore.DeletedMessage);
        }

        db.Entry(month).Property(m => m.RowVersion).OriginalValue = rowVersion;
        var entries = await db.FinanceEntries.Where(e => e.FinanceMonthId == id).ToListAsync(cancellationToken);
        var balances = await db.FinanceBalances.Where(b => b.FinanceMonthId == id).ToListAsync(cancellationToken);
        var categories = (await db.FinanceCategories.AsNoTracking()
            .Select(c => new FinanceCategoryInfo(c.Id, c.ParentId, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(cancellationToken)).ToDictionary(c => c.Id);
        var accounts = await db.FinanceAccounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name, cancellationToken);
        var key = id.ToString(CultureInfo.InvariantCulture);
        var changed = false;

        foreach (var line in changes.Lines)
        {
            if (!categories.TryGetValue(line.CategoryId, out var category))
            {
                continue;
            }

            var actual = FinanceRules.Cents(line.Actual);
            var budget = FinanceRules.Cents(line.Budget);
            var entry = entries.Find(e => e.CategoryId == line.CategoryId);
            var label = FinanceRules.Label(category, categories);
            changed |= Track(key, $"{label}: actual", entry?.Actual, actual);
            changed |= Track(key, $"{label}: budget", entry?.Budget, budget);
            if (actual is null && budget is null)
            {
                if (entry is not null)
                {
                    db.FinanceEntries.Remove(entry);
                }
            }
            else if (entry is null)
            {
                db.FinanceEntries.Add(new FinanceEntry { FinanceMonthId = id, CategoryId = line.CategoryId, Actual = actual, Budget = budget });
            }
            else
            {
                entry.Actual = actual;
                entry.Budget = budget;
            }
        }

        foreach (var (accountId, value) in changes.Balances)
        {
            if (!accounts.TryGetValue(accountId, out var accountName))
            {
                continue;
            }

            var amount = FinanceRules.Cents(value);
            var balance = balances.Find(b => b.AccountId == accountId);
            changed |= Track(key, $"Balance, {accountName}", balance?.Balance, amount);
            if (amount is null)
            {
                if (balance is not null)
                {
                    db.FinanceBalances.Remove(balance);
                }
            }
            else if (balance is null)
            {
                db.FinanceBalances.Add(new FinanceBalance { FinanceMonthId = id, AccountId = accountId, Balance = amount.Value });
            }
            else
            {
                balance.Balance = amount.Value;
            }
        }

        var note = string.IsNullOrWhiteSpace(changes.Note) ? null : changes.Note.Trim().ReplaceLineEndings("\n");
        if (note != month.Note)
        {
            month.Note = note;
            changed = true;
        }

        if (!changed)
        {
            db.ChangeTracker.Clear();
            return SaveOutcome<FinanceMonthDetail>.Success();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        month.UpdatedUtc = now;
        month.UpdatedByName = currentUser.UserName;
        if (month.IsPublished)
        {
            month.RevisedUtc = now;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || DbErrors.IsUniqueViolation(ex))
        {
            // Someone else saved this month first (or the same form was sent twice).
            db.ChangeTracker.Clear();
            var current = await GetAsync(id, cancellationToken);
            if (current is null)
            {
                return SaveOutcome<FinanceMonthDetail>.Failed(ContentStore.DeletedMessage);
            }

            if (AlreadySaved(current, changes, note))
            {
                return SaveOutcome<FinanceMonthDetail>.Success();
            }

            return SaveOutcome<FinanceMonthDetail>.Conflicted(
                current, new ConflictInfo(current.Month.UpdatedByName ?? "another user", current.Month.UpdatedUtc));
        }

        return SaveOutcome<FinanceMonthDetail>.Success();
    }

    /// <summary>Shows the month to members (or takes it back to a draft).</summary>
    public Task<SaveOutcome<FinanceMonth>> PublishAsync(int id, byte[] rowVersion, bool publish, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return store.UpdateAsync<FinanceMonth>(
            id,
            rowVersion,
            m =>
            {
                m.IsPublished = publish;
                m.PublishedUtc ??= publish ? now : null;
            },
            ImageChange.Keep,
            null,
            cancellationToken);
    }

    /// <summary>Only drafts that were never published can be deleted.</summary>
    public async Task<SaveOutcome<FinanceMonth>> DeleteAsync(int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var month = await db.FinanceMonths.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (month is null)
        {
            return SaveOutcome<FinanceMonth>.Success();
        }

        if (month.IsPublished || month.PublishedUtc is not null)
        {
            return SaveOutcome<FinanceMonth>.Failed("This month was published, so it can't be deleted. Correct its figures instead: members will see it marked Revised.");
        }

        return await store.DeleteAsync<FinanceMonth>(id, rowVersion, cancellationToken);
    }

    private bool Track(string key, string field, decimal? oldValue, decimal? newValue)
    {
        if (oldValue == newValue)
        {
            return false;
        }

        audit.Record(nameof(FinanceMonth), key, field, Format(oldValue), Format(newValue));
        return true;
    }

    private static string? Format(decimal? value) => value?.ToString("0.00", CultureInfo.InvariantCulture);

    private static bool AlreadySaved(FinanceMonthDetail current, FinanceMonthChanges changes, string? note)
    {
        if (current.Month.Note != note)
        {
            return false;
        }

        foreach (var line in changes.Lines)
        {
            var stored = current.Amounts.GetValueOrDefault(line.CategoryId);
            if (stored?.Actual != FinanceRules.Cents(line.Actual) || stored?.Budget != FinanceRules.Cents(line.Budget))
            {
                return false;
            }
        }

        return changes.Balances.All(b => (current.Balances.TryGetValue(b.Key, out var v) ? v : (decimal?)null) == FinanceRules.Cents(b.Value));
    }
}
