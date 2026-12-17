using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record AttendanceRow(int Id, DateOnly ServiceDate, string ServiceName, int Count, int? Visitors, string? Note);

public sealed record AttendanceCount(string ServiceName, int Count);

/// <summary>Head counts for the most recent date that has any (the public "Last Sunday" card).</summary>
public sealed record AttendanceDay(DateOnly Date, IReadOnlyList<AttendanceCount> Services)
{
    public int Total => Services.Sum(s => s.Count);
}

/// <summary>Attendance entered by ushers: one record per service per date (unique in SQL Server).</summary>
public sealed class AttendanceService(ChurchDbContext db, ContentStore store)
{
    public const int PageSize = 30;

    public async Task<PagedResult<AttendanceRow>> ListAsync(int page, CancellationToken cancellationToken)
    {
        (page, var pageSize) = Paging.Clamp(page, PageSize);
        var query = db.AttendanceRecords.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.ServiceDate).ThenBy(r => r.ServiceName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new AttendanceRow(r.Id, r.ServiceDate, r.ServiceName, r.Count, r.Visitors, r.Note))
            .ToListAsync(cancellationToken);
        return new PagedResult<AttendanceRow>(items, page, pageSize, total);
    }

    /// <summary>All records between two dates (inclusive), oldest first, for the trend charts.</summary>
    public async Task<IReadOnlyList<AttendanceRow>> RangeAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
        await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.ServiceDate >= from && r.ServiceDate <= to)
            .OrderBy(r => r.ServiceDate).ThenBy(r => r.ServiceName)
            .Select(r => new AttendanceRow(r.Id, r.ServiceDate, r.ServiceName, r.Count, r.Visitors, null))
            .ToListAsync(cancellationToken);

    /// <summary>The latest date on or before <paramref name="today"/> with attendance, or null.</summary>
    public async Task<AttendanceDay?> LatestAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var dates = db.AttendanceRecords.AsNoTracking().Where(r => r.ServiceDate <= today);
        if (!await dates.AnyAsync(cancellationToken))
        {
            return null;
        }

        var date = await dates.MaxAsync(r => r.ServiceDate, cancellationToken);
        var services = await db.AttendanceRecords.AsNoTracking()
            .Where(r => r.ServiceDate == date)
            .OrderBy(r => r.ServiceName)
            .Select(r => new AttendanceCount(r.ServiceName, r.Count))
            .ToListAsync(cancellationToken);
        return new AttendanceDay(date, services);
    }

    public Task<AttendanceRecord?> GetForEditAsync(int id, CancellationToken cancellationToken) =>
        db.AttendanceRecords.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    /// <summary>The record already entered for this service and date, if any (to link to it).</summary>
    public Task<int?> FindAsync(DateOnly date, string serviceName, CancellationToken cancellationToken) =>
        db.AttendanceRecords.AsNoTracking()
            .Where(r => r.ServiceDate == date && r.ServiceName == serviceName)
            .Select(r => (int?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<CreateOutcome> CreateAsync(AttendanceRecord record, CancellationToken cancellationToken) =>
        store.CreateAsync(record, ImageChange.Keep, Attendance.DuplicateMessage(record.ServiceName, record.ServiceDate), cancellationToken);

    public async Task<SaveOutcome<AttendanceRecord>> UpdateAsync(
        int id, byte[] rowVersion, Action<AttendanceRecord> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-service";
        var label = "";
        var outcome = await store.UpdateAsync<AttendanceRecord>(
            id,
            rowVersion,
            r =>
            {
                apply(r);
                label = Attendance.DuplicateMessage(r.ServiceName, r.ServiceDate);
            },
            ImageChange.Keep,
            duplicate,
            cancellationToken);
        return outcome.Errors.Contains(duplicate) ? SaveOutcome<AttendanceRecord>.Failed(label) : outcome;
    }

    public Task<SaveOutcome<AttendanceRecord>> DeleteAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        store.DeleteAsync<AttendanceRecord>(id, rowVersion, cancellationToken);
}
