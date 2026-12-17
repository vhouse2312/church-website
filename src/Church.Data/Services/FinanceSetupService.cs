using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record FinanceCategoryRow(FinanceCategoryInfo Category, bool HasChildren, bool InUse);

public sealed record FinanceAccountRow(FinanceAccountInfo Account, bool InUse);

/// <summary>The report's categories (two levels) and the bank accounts whose balances are reported.</summary>
public sealed class FinanceSetupService(ChurchDbContext db, ContentStore store)
{
    public static string DuplicateCategory(string name) => $"There's already a line called \"{name}\" there. Use another name.";

    public static string DuplicateAccount(string name) => $"There's already an account called \"{name}\".";

    public async Task<IReadOnlyList<FinanceCategoryInfo>> CategoriesAsync(CancellationToken cancellationToken) =>
        FinanceRules.Ordered(await db.FinanceCategories.AsNoTracking()
            .Select(c => new FinanceCategoryInfo(c.Id, c.ParentId, c.Name, c.Kind, c.SortOrder, c.IsActive))
            .ToListAsync(cancellationToken));

    /// <summary>Categories in report order, with whether each has lines under it or amounts entered.</summary>
    public async Task<IReadOnlyList<FinanceCategoryRow>> CategoryRowsAsync(CancellationToken cancellationToken)
    {
        var categories = await CategoriesAsync(cancellationToken);
        var used = (await db.FinanceEntries.AsNoTracking().Select(e => e.CategoryId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        var parents = categories.Where(c => c.ParentId is not null).Select(c => c.ParentId!.Value).ToHashSet();
        return categories.Select(c => new FinanceCategoryRow(c, parents.Contains(c.Id), used.Contains(c.Id))).ToList();
    }

    public Task<FinanceCategory?> GetCategoryAsync(int id, CancellationToken cancellationToken) =>
        db.FinanceCategories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    /// <summary>Null when <paramref name="parentId"/> is a valid group for category <paramref name="id"/>; otherwise why not.</summary>
    public async Task<string?> CheckParentAsync(int? id, int? parentId, CancellationToken cancellationToken)
    {
        if (parentId is null)
        {
            return null;
        }

        if (parentId == id)
        {
            return "A line can't be in its own group.";
        }

        var parent = await db.FinanceCategories.AsNoTracking().SingleOrDefaultAsync(c => c.Id == parentId, cancellationToken);
        if (parent is null)
        {
            return "That group no longer exists.";
        }

        if (parent.ParentId is not null)
        {
            return "Groups can only be one level deep. Choose a top-level group.";
        }

        if (id is not null && await db.FinanceCategories.AnyAsync(c => c.ParentId == id, cancellationToken))
        {
            return "This line has lines under it, so it has to stay at the top level.";
        }

        return null;
    }

    public async Task<CreateOutcome> CreateCategoryAsync(FinanceCategory category, CancellationToken cancellationToken)
    {
        await InheritKindAsync(category, cancellationToken);
        return await store.CreateAsync(category, ImageChange.Keep, DuplicateCategory(category.Name), cancellationToken);
    }

    public async Task<SaveOutcome<FinanceCategory>> UpdateCategoryAsync(
        int id, byte[] rowVersion, Action<FinanceCategory> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-category";
        var name = "";
        FinanceKind? parentKind = null;
        var probe = new FinanceCategory();
        apply(probe);
        if (probe.ParentId is int parentId)
        {
            parentKind = await db.FinanceCategories.Where(c => c.Id == parentId).Select(c => (FinanceKind?)c.Kind).SingleOrDefaultAsync(cancellationToken);
        }

        var outcome = await store.UpdateAsync<FinanceCategory>(
            id,
            rowVersion,
            c =>
            {
                apply(c);
                c.Kind = parentKind ?? c.Kind;
                name = c.Name;
            },
            ImageChange.Keep,
            duplicate,
            cancellationToken);
        if (outcome.Errors.Contains(duplicate))
        {
            return SaveOutcome<FinanceCategory>.Failed(DuplicateCategory(name));
        }

        if (outcome.Succeeded)
        {
            // Lines under a group always have the group's kind.
            db.ChangeTracker.Clear();
            var kind = await db.FinanceCategories.Where(c => c.Id == id).Select(c => c.Kind).SingleAsync(cancellationToken);
            var children = await db.FinanceCategories.Where(c => c.ParentId == id && c.Kind != kind).ToListAsync(cancellationToken);
            if (children.Count > 0)
            {
                children.ForEach(c => c.Kind = kind);
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        return outcome;
    }

    /// <summary>Deletes a category nobody has used yet. Used ones are turned off instead, so old months stay complete.</summary>
    public async Task<SaveOutcome<FinanceCategory>> DeleteCategoryAsync(int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        if (await db.FinanceCategories.AnyAsync(c => c.ParentId == id, cancellationToken))
        {
            return SaveOutcome<FinanceCategory>.Failed("Move or delete the lines under it first.");
        }

        if (await db.FinanceEntries.AnyAsync(e => e.CategoryId == id, cancellationToken))
        {
            return SaveOutcome<FinanceCategory>.Failed("Amounts were entered for it, so it can't be deleted. Turn it off instead: it stays on old months only.");
        }

        return await store.DeleteAsync<FinanceCategory>(id, rowVersion, cancellationToken);
    }

    /// <summary>Adds the common starting list when there are no categories yet. Returns how many were added.</summary>
    public async Task<int> AddStarterCategoriesAsync(CancellationToken cancellationToken)
    {
        if (await db.FinanceCategories.AnyAsync(cancellationToken))
        {
            return 0;
        }

        var added = 0;
        var order = 0;
        foreach (var (name, kind, children) in FinanceRules.StarterCategories)
        {
            var top = new FinanceCategory { Name = name, Kind = kind, SortOrder = order += 10 };
            var created = await store.CreateAsync(top, ImageChange.Keep, null, cancellationToken);
            added++;
            var childOrder = 0;
            foreach (var child in children)
            {
                await store.CreateAsync(new FinanceCategory { Name = child, Kind = kind, ParentId = created.Id, SortOrder = childOrder += 10 }, ImageChange.Keep, null, cancellationToken);
                added++;
            }
        }

        return added;
    }

    public async Task<IReadOnlyList<FinanceAccountInfo>> AccountsAsync(CancellationToken cancellationToken) =>
        await db.FinanceAccounts.AsNoTracking()
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Name)
            .Select(a => new FinanceAccountInfo(a.Id, a.Name, a.SortOrder, a.IsActive))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FinanceAccountRow>> AccountRowsAsync(CancellationToken cancellationToken)
    {
        var accounts = await AccountsAsync(cancellationToken);
        var used = (await db.FinanceBalances.AsNoTracking().Select(b => b.AccountId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        return accounts.Select(a => new FinanceAccountRow(a, used.Contains(a.Id))).ToList();
    }

    public Task<FinanceAccount?> GetAccountAsync(int id, CancellationToken cancellationToken) =>
        db.FinanceAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<CreateOutcome> CreateAccountAsync(FinanceAccount account, CancellationToken cancellationToken) =>
        store.CreateAsync(account, ImageChange.Keep, DuplicateAccount(account.Name), cancellationToken);

    public async Task<SaveOutcome<FinanceAccount>> UpdateAccountAsync(
        int id, byte[] rowVersion, Action<FinanceAccount> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-account";
        var name = "";
        var outcome = await store.UpdateAsync<FinanceAccount>(id, rowVersion, a => { apply(a); name = a.Name; }, ImageChange.Keep, duplicate, cancellationToken);
        return outcome.Errors.Contains(duplicate) ? SaveOutcome<FinanceAccount>.Failed(DuplicateAccount(name)) : outcome;
    }

    public async Task<SaveOutcome<FinanceAccount>> DeleteAccountAsync(int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        if (await db.FinanceBalances.AnyAsync(b => b.AccountId == id, cancellationToken))
        {
            return SaveOutcome<FinanceAccount>.Failed("Balances were entered for it, so it can't be deleted. Turn it off instead.");
        }

        return await store.DeleteAsync<FinanceAccount>(id, rowVersion, cancellationToken);
    }

    private async Task InheritKindAsync(FinanceCategory category, CancellationToken cancellationToken)
    {
        if (category.ParentId is int parentId
            && await db.FinanceCategories.Where(c => c.Id == parentId).Select(c => (FinanceKind?)c.Kind).SingleOrDefaultAsync(cancellationToken) is { } kind)
        {
            category.Kind = kind;
        }
    }
}
