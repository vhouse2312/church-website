using System.Globalization;
using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record FundRow(FundInfo Fund, bool InUse);

public sealed record DepositRow(int Id, DateOnly Date, int Gifts, decimal Total, decimal? SlipTotal, bool IsClosed);

public sealed record DepositDetail(Deposit Deposit, IReadOnlyList<GiftLine> Gifts)
{
    public decimal Total => Gifts.Sum(g => g.Amount);
}

/// <summary>One row of the gift form. Id 0 = new (its RequestId makes a resubmit harmless).</summary>
public sealed record GiftChange(int Id, int? GiverId, int FundId, GiftMethod Method, string? CheckNumber, decimal? Amount, Guid RequestId, bool Remove);

public sealed record DepositChanges(DateOnly Date, decimal? SlipTotal, string? Note, IReadOnlyList<GiftChange> Gifts);

public sealed record StatementRow(int GiverId, string Name, string? EnvelopeNumber, int Gifts, decimal Total, bool HasAddress);

public sealed record StatementLine(DateOnly Date, string Fund, GiftMethod Method, string? CheckNumber, decimal Amount);

public sealed record GiverStatement(Giver Giver, int Year, IReadOnlyList<StatementLine> Lines)
{
    public decimal Total => Lines.Sum(l => l.Amount);

    public IReadOnlyList<FundTotal> ByFund => Lines.GroupBy(l => l.Fund)
        .Select(g => new FundTotal(g.Key, g.Sum(l => l.Amount), g.Count())).OrderByDescending(f => f.Amount).ToList();
}

public sealed record GivingYear(int Year, IReadOnlyList<FundTotal> Funds, int Gifts, decimal Total, decimal NoName);

/// <summary>
/// Individual giving records (ManageGiving: Finance, Pastor, Admin): funds, givers, deposits of gifts,
/// year totals and year-end statements. Gift changes are written to the history of their deposit.
/// </summary>
public sealed class GivingService(ChurchDbContext db, ContentStore store, AuditService audit, ICurrentUser currentUser, TimeProvider clock)
{
    public const int PageSize = 30;

    public static string DuplicateFund(string name) => $"There's already a fund called \"{name}\".";

    public static string DuplicateEnvelope(string? number) => $"Envelope number {number} is already used by another giver.";

    public const string ClosedMessage = "This deposit is closed. Reopen it to make changes.";

    // ---- Funds ----
    public async Task<IReadOnlyList<FundInfo>> FundsAsync(CancellationToken cancellationToken) =>
        await db.GivingFunds.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.Name)
            .Select(f => new FundInfo(f.Id, f.Name, f.SortOrder, f.IsActive)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FundRow>> FundRowsAsync(CancellationToken cancellationToken)
    {
        var used = await db.Gifts.AsNoTracking().Select(g => g.FundId).Distinct().ToListAsync(cancellationToken);
        return (await FundsAsync(cancellationToken)).Select(f => new FundRow(f, used.Contains(f.Id))).ToList();
    }

    public Task<GivingFund?> GetFundAsync(int id, CancellationToken cancellationToken) =>
        db.GivingFunds.AsNoTracking().SingleOrDefaultAsync(f => f.Id == id, cancellationToken);

    public Task<CreateOutcome> CreateFundAsync(GivingFund fund, CancellationToken cancellationToken) =>
        store.CreateAsync(fund, ImageChange.Keep, DuplicateFund(fund.Name), cancellationToken);

    public async Task<SaveOutcome<GivingFund>> UpdateFundAsync(int id, byte[] rowVersion, Action<GivingFund> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-fund";
        var name = "";
        var outcome = await store.UpdateAsync<GivingFund>(id, rowVersion, f => { apply(f); name = f.Name; }, ImageChange.Keep, duplicate, cancellationToken);
        return outcome.Errors.Contains(duplicate) ? SaveOutcome<GivingFund>.Failed(DuplicateFund(name)) : outcome;
    }

    public async Task<SaveOutcome<GivingFund>> DeleteFundAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        await db.Gifts.AnyAsync(g => g.FundId == id, cancellationToken)
            ? SaveOutcome<GivingFund>.Failed("Gifts were recorded to this fund, so it can't be deleted. Turn it off instead.")
            : await store.DeleteAsync<GivingFund>(id, rowVersion, cancellationToken);

    public async Task<int> AddStarterFundsAsync(CancellationToken cancellationToken)
    {
        if (await db.GivingFunds.AnyAsync(cancellationToken))
        {
            return 0;
        }

        var order = 0;
        foreach (var name in GivingRules.StarterFunds)
        {
            await store.CreateAsync(new GivingFund { Name = name, SortOrder = order += 10 }, ImageChange.Keep, null, cancellationToken);
        }

        return GivingRules.StarterFunds.Count;
    }

    // ---- Givers ----
    public async Task<PagedResult<GiverInfo>> SearchGiversAsync(string? search, int page, CancellationToken cancellationToken)
    {
        (page, var pageSize) = Paging.Clamp(page, PageSize);
        var query = db.Givers.AsNoTracking();
        if (GivingRules.Clean(search) is { } text)
        {
            var envelope = text.TrimStart('#');
            query = query.Where(g => g.Name.Contains(text) || g.EnvelopeNumber == envelope);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(g => g.Name).ThenBy(g => g.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(g => new GiverInfo(g.Id, g.Name, g.EnvelopeNumber, g.IsActive)).ToListAsync(cancellationToken);
        return new PagedResult<GiverInfo>(items, page, pageSize, total);
    }

    /// <summary>Every giver, for the gift form's list (inactive ones only when already on a gift).</summary>
    public async Task<IReadOnlyList<GiverInfo>> GiverOptionsAsync(IEnumerable<int> keep, CancellationToken cancellationToken)
    {
        var ids = keep.ToList();
        return await db.Givers.AsNoTracking().Where(g => g.IsActive || ids.Contains(g.Id)).OrderBy(g => g.Name)
            .Select(g => new GiverInfo(g.Id, g.Name, g.EnvelopeNumber, g.IsActive)).ToListAsync(cancellationToken);
    }

    public Task<Giver?> GetGiverAsync(int id, CancellationToken cancellationToken) =>
        db.Givers.AsNoTracking().SingleOrDefaultAsync(g => g.Id == id, cancellationToken);

    public Task<CreateOutcome> CreateGiverAsync(Giver giver, CancellationToken cancellationToken) =>
        store.CreateAsync(giver, ImageChange.Keep, DuplicateEnvelope(giver.EnvelopeNumber), cancellationToken);

    public async Task<SaveOutcome<Giver>> UpdateGiverAsync(int id, byte[] rowVersion, Action<Giver> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-envelope";
        string? number = null;
        var outcome = await store.UpdateAsync<Giver>(id, rowVersion, g => { apply(g); number = g.EnvelopeNumber; }, ImageChange.Keep, duplicate, cancellationToken);
        return outcome.Errors.Contains(duplicate) ? SaveOutcome<Giver>.Failed(DuplicateEnvelope(number)) : outcome;
    }

    public async Task<SaveOutcome<Giver>> DeleteGiverAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        await db.Gifts.AnyAsync(g => g.GiverId == id, cancellationToken)
            ? SaveOutcome<Giver>.Failed("Gifts are recorded for this giver, so they can't be deleted (their statements would change). Turn them off instead.")
            : await store.DeleteAsync<Giver>(id, rowVersion, cancellationToken);

    /// <summary>A giver's total for each year they gave, newest first.</summary>
    public async Task<IReadOnlyList<(int Year, decimal Total)>> GiverYearsAsync(int giverId, CancellationToken cancellationToken)
    {
        var rows = await (from g in db.Gifts.AsNoTracking()
                          join d in db.Deposits.AsNoTracking() on g.DepositId equals d.Id
                          where g.GiverId == giverId
                          select new { d.DepositDate, g.Amount }).ToListAsync(cancellationToken);
        return rows.GroupBy(r => r.DepositDate.Year).OrderByDescending(g => g.Key).Select(g => (g.Key, g.Sum(r => r.Amount))).ToList();
    }

    // ---- Deposits ----
    public async Task<PagedResult<DepositRow>> DepositsAsync(int page, CancellationToken cancellationToken)
    {
        (page, var pageSize) = Paging.Clamp(page, PageSize);
        var total = await db.Deposits.CountAsync(cancellationToken);
        var items = await db.Deposits.AsNoTracking()
            .OrderByDescending(d => d.DepositDate).ThenByDescending(d => d.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(d => new DepositRow(
                d.Id,
                d.DepositDate,
                db.Gifts.Count(g => g.DepositId == d.Id),
                db.Gifts.Where(g => g.DepositId == d.Id).Sum(g => (decimal?)g.Amount) ?? 0,
                d.SlipTotal,
                d.IsClosed))
            .ToListAsync(cancellationToken);
        return new PagedResult<DepositRow>(items, page, pageSize, total);
    }

    public Task<CreateOutcome> CreateDepositAsync(DateOnly date, Guid requestId, CancellationToken cancellationToken) =>
        store.CreateAsync(new Deposit { DepositDate = date, RequestId = requestId }, ImageChange.Keep, null, cancellationToken);

    public async Task<DepositDetail?> GetDepositAsync(int id, CancellationToken cancellationToken)
    {
        var deposit = await db.Deposits.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (deposit is null)
        {
            return null;
        }

        var gifts = await db.Gifts.AsNoTracking().Where(g => g.DepositId == id).OrderBy(g => g.Id)
            .Select(g => new GiftLine(g.Id, g.GiverId, g.FundId, g.Method, g.CheckNumber, g.Amount, g.RequestId))
            .ToListAsync(cancellationToken);
        return new DepositDetail(deposit, gifts);
    }

    /// <summary>
    /// Saves the deposit and its gift rows: new rows are added (once, however often the form is sent),
    /// changed rows updated, ticked or emptied rows removed. Each gift change goes into the deposit's history.
    /// </summary>
    public async Task<SaveOutcome<DepositDetail>> SaveDepositAsync(int id, byte[] rowVersion, DepositChanges changes, CancellationToken cancellationToken)
    {
        var deposit = await db.Deposits.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (deposit is null)
        {
            return SaveOutcome<DepositDetail>.Failed(ContentStore.DeletedMessage);
        }

        if (deposit.IsClosed)
        {
            return SaveOutcome<DepositDetail>.Failed(ClosedMessage);
        }

        db.Entry(deposit).Property(d => d.RowVersion).OriginalValue = rowVersion;
        var gifts = await db.Gifts.Where(g => g.DepositId == id).ToListAsync(cancellationToken);
        var funds = await db.GivingFunds.AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Name, cancellationToken);
        var giverIds = changes.Gifts.Select(g => g.GiverId).Concat(gifts.Select(g => g.GiverId)).OfType<int>().Distinct().ToList();
        var givers = (await db.Givers.AsNoTracking().Where(g => giverIds.Contains(g.Id))
            .Select(g => new GiverInfo(g.Id, g.Name, g.EnvelopeNumber, g.IsActive)).ToListAsync(cancellationToken))
            .ToDictionary(g => g.Id, g => g.Label);
        var key = id.ToString(CultureInfo.InvariantCulture);
        var changed = false;

        foreach (var change in changes.Gifts)
        {
            var amount = FinanceRules.Cents(change.Amount);
            var keep = !change.Remove && amount is > 0;
            if (keep && (!funds.ContainsKey(change.FundId) || (change.GiverId is int giverId && !givers.ContainsKey(giverId))))
            {
                return SaveOutcome<DepositDetail>.Failed("A gift's giver or fund no longer exists. Reload the page and try again.");
            }

            var checkNumber = change.Method == GiftMethod.Check ? GivingRules.Clean(change.CheckNumber) : null;
            var wanted = new GiftLine(change.Id, change.GiverId, change.FundId, change.Method, checkNumber, amount ?? 0, change.RequestId);
            var existing = change.Id > 0 ? gifts.Find(g => g.Id == change.Id) : gifts.Find(g => g.RequestId == change.RequestId);
            if (existing is null)
            {
                if (!keep || change.Id > 0)
                {
                    continue; // a blank row, or a gift someone else already removed
                }

                db.Gifts.Add(new Gift
                {
                    DepositId = id,
                    GiverId = wanted.GiverId,
                    FundId = wanted.FundId,
                    Method = wanted.Method,
                    CheckNumber = wanted.CheckNumber,
                    Amount = wanted.Amount,
                    RequestId = change.RequestId == Guid.Empty ? Guid.NewGuid() : change.RequestId,
                });
                audit.Record(nameof(Deposit), key, "Gift added", null, GivingRules.Describe(wanted, givers, funds));
                changed = true;
                continue;
            }

            var before = Line(existing);
            if (!keep)
            {
                if (change.Id > 0)
                {
                    db.Gifts.Remove(existing);
                    audit.Record(nameof(Deposit), key, "Gift removed", GivingRules.Describe(before, givers, funds), null);
                    changed = true;
                }

                continue;
            }

            if (before with { Id = 0, RequestId = Guid.Empty } != wanted with { Id = 0, RequestId = Guid.Empty })
            {
                existing.GiverId = wanted.GiverId;
                existing.FundId = wanted.FundId;
                existing.Method = wanted.Method;
                existing.CheckNumber = wanted.CheckNumber;
                existing.Amount = wanted.Amount;
                audit.Record(nameof(Deposit), key, "Gift changed", GivingRules.Describe(before, givers, funds), GivingRules.Describe(wanted, givers, funds));
                changed = true;
            }
        }

        var slip = FinanceRules.Cents(changes.SlipTotal);
        var note = GivingRules.Clean(changes.Note)?.ReplaceLineEndings("\n");
        if (deposit.DepositDate != changes.Date || deposit.SlipTotal != slip || deposit.Note != note)
        {
            deposit.DepositDate = changes.Date;
            deposit.SlipTotal = slip;
            deposit.Note = note;
            changed = true;
        }

        if (!changed)
        {
            db.ChangeTracker.Clear();
            return SaveOutcome<DepositDetail>.Success();
        }

        deposit.UpdatedUtc = clock.GetUtcNow().UtcDateTime;
        deposit.UpdatedByName = currentUser.UserName;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || DbErrors.IsUniqueViolation(ex))
        {
            // Someone else saved this deposit first, or the same form was sent twice.
            db.ChangeTracker.Clear();
            var current = await GetDepositAsync(id, cancellationToken);
            if (current is null)
            {
                return SaveOutcome<DepositDetail>.Failed(ContentStore.DeletedMessage);
            }

            return AlreadySaved(current, changes, slip, note)
                ? SaveOutcome<DepositDetail>.Success()
                : SaveOutcome<DepositDetail>.Conflicted(current, new ConflictInfo(current.Deposit.UpdatedByName ?? "another user", current.Deposit.UpdatedUtc));
        }

        return SaveOutcome<DepositDetail>.Success();
    }

    public Task<SaveOutcome<Deposit>> SetClosedAsync(int id, byte[] rowVersion, bool closed, CancellationToken cancellationToken) =>
        store.UpdateAsync<Deposit>(id, rowVersion, d => d.IsClosed = closed, ImageChange.Keep, null, cancellationToken);

    /// <summary>Only empty, open deposits can be deleted (remove the gifts first, so each removal is in the history).</summary>
    public async Task<SaveOutcome<Deposit>> DeleteDepositAsync(int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var deposit = await db.Deposits.AsNoTracking().SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (deposit is null)
        {
            return SaveOutcome<Deposit>.Success();
        }

        if (deposit.IsClosed)
        {
            return SaveOutcome<Deposit>.Failed(ClosedMessage);
        }

        return await db.Gifts.AnyAsync(g => g.DepositId == id, cancellationToken)
            ? SaveOutcome<Deposit>.Failed("Remove its gifts first, then delete the deposit.")
            : await store.DeleteAsync<Deposit>(id, rowVersion, cancellationToken);
    }

    // ---- Years and statements ----
    public async Task<IReadOnlyList<int>> YearsAsync(CancellationToken cancellationToken)
    {
        var dates = await db.Deposits.AsNoTracking().Select(d => d.DepositDate).Distinct().ToListAsync(cancellationToken);
        var thisYear = clock.GetUtcNow().Year;
        return dates.Select(d => d.Year).Append(thisYear).Distinct().OrderDescending().ToList();
    }

    public async Task<GivingYear> YearAsync(int year, CancellationToken cancellationToken)
    {
        var gifts = (await GiftsInYear(year).ToListAsync(cancellationToken)).Select(Line).ToList();
        var funds = await FundsAsync(cancellationToken);
        return new GivingYear(year, GivingRules.ByFund(gifts, funds), gifts.Count, gifts.Sum(g => g.Amount), gifts.Where(g => g.GiverId is null).Sum(g => g.Amount));
    }

    public async Task<IReadOnlyList<StatementRow>> StatementRowsAsync(int year, CancellationToken cancellationToken)
    {
        var totals = await GiftsInYear(year).Where(g => g.GiverId != null)
            .GroupBy(g => g.GiverId!.Value)
            .Select(g => new { GiverId = g.Key, Count = g.Count(), Total = g.Sum(x => x.Amount) })
            .ToListAsync(cancellationToken);
        var ids = totals.Select(t => t.GiverId).ToList();
        var givers = await db.Givers.AsNoTracking().Where(g => ids.Contains(g.Id)).ToDictionaryAsync(g => g.Id, cancellationToken);
        return totals.Where(t => givers.ContainsKey(t.GiverId))
            .Select(t =>
            {
                var g = givers[t.GiverId];
                return new StatementRow(g.Id, g.Name, g.EnvelopeNumber, t.Count, t.Total, !string.IsNullOrWhiteSpace(g.AddressLine1));
            })
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Year-end statements for one giver, or for everyone who gave that year (<paramref name="giverId"/> null).</summary>
    public async Task<IReadOnlyList<GiverStatement>> StatementsAsync(int year, int? giverId, CancellationToken cancellationToken)
    {
        var (start, end) = YearRange(year);
        var lines = await (from g in db.Gifts.AsNoTracking()
                           join d in db.Deposits.AsNoTracking() on g.DepositId equals d.Id
                           join f in db.GivingFunds.AsNoTracking() on g.FundId equals f.Id
                           where d.DepositDate >= start && d.DepositDate < end && g.GiverId != null && (giverId == null || g.GiverId == giverId)
                           orderby d.DepositDate, g.Id
                           select new { GiverId = g.GiverId!.Value, d.DepositDate, Fund = f.Name, g.Method, g.CheckNumber, g.Amount })
            .ToListAsync(cancellationToken);
        var ids = lines.Select(l => l.GiverId).Distinct().ToList();
        var givers = await db.Givers.AsNoTracking().Where(g => ids.Contains(g.Id)).ToListAsync(cancellationToken);
        return givers.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new GiverStatement(g, year, lines.Where(l => l.GiverId == g.Id)
                .Select(l => new StatementLine(l.DepositDate, l.Fund, l.Method, l.CheckNumber, l.Amount)).ToList()))
            .ToList();
    }

    /// <summary>Gifts in deposits dated in the year. Entities, so callers can filter and group in SQL before projecting.</summary>
    private IQueryable<Gift> GiftsInYear(int year)
    {
        var (start, end) = YearRange(year);
        return db.Gifts.AsNoTracking().Where(g => db.Deposits.Any(d => d.Id == g.DepositId && d.DepositDate >= start && d.DepositDate < end));
    }

    private static (DateOnly From, DateOnly To) YearRange(int year) => (new DateOnly(year, 1, 1), new DateOnly(year + 1, 1, 1));

    private static GiftLine Line(Gift g) => new(g.Id, g.GiverId, g.FundId, g.Method, g.CheckNumber, g.Amount, g.RequestId);

    private static bool AlreadySaved(DepositDetail current, DepositChanges changes, decimal? slip, string? note)
    {
        if (current.Deposit.DepositDate != changes.Date || current.Deposit.SlipTotal != slip || current.Deposit.Note != note)
        {
            return false;
        }

        foreach (var change in changes.Gifts)
        {
            var amount = FinanceRules.Cents(change.Amount);
            var keep = !change.Remove && amount is > 0;
            var stored = change.Id > 0
                ? current.Gifts.FirstOrDefault(g => g.Id == change.Id)
                : current.Gifts.FirstOrDefault(g => g.RequestId == change.RequestId);
            if (!keep)
            {
                if (change.Id > 0 && stored is not null)
                {
                    return false;
                }

                continue;
            }

            var checkNumber = change.Method == GiftMethod.Check ? GivingRules.Clean(change.CheckNumber) : null;
            if (stored is null || stored.GiverId != change.GiverId || stored.FundId != change.FundId || stored.Method != change.Method
                || stored.CheckNumber != checkNumber || stored.Amount != amount)
            {
                return false;
            }
        }

        return true;
    }
}
