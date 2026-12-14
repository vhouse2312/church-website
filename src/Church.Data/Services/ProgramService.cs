using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record ProgramListItem(int Id, DateOnly ServiceDate, string Title, string? Theme, bool IsDraft, bool HasPdf, bool HasText);

public sealed record ProgramDetail(
    int Id, DateOnly ServiceDate, string Title, string? Theme, string? Speaker, string? OrderOfService,
    string? Announcements, bool IsDraft, string? PdfKey, long? PdfBytes, DateTime? UpdatedUtc);

/// <summary>What to do with a program's PDF when saving.</summary>
public sealed record PdfChange(ImageChangeKind Kind, byte[]? Content = null)
{
    public static readonly PdfChange Keep = new(ImageChangeKind.Keep);

    public static readonly PdfChange Remove = new(ImageChangeKind.Remove);

    public static PdfChange Replace(byte[] pdf) => new(ImageChangeKind.Replace, pdf);
}

/// <summary>
/// Weekly programs: public reads plus saves that keep the PDF file and the database row in step
/// (new file written first, old file removed only after the save succeeds).
/// </summary>
public sealed class ProgramService(ChurchDbContext db, ContentStore store, IDocumentStore documents)
{
    public const string DuplicateDate = "There is already a program for that date. Edit that one instead.";

    /// <summary>The program to show now: the next published one on or after today, otherwise the latest past one.</summary>
    public async Task<ProgramDetail?> CurrentAsync(DateOnly today, CancellationToken cancellationToken) =>
        await Details(Published().Where(p => p.ServiceDate >= today).OrderBy(p => p.ServiceDate)).FirstOrDefaultAsync(cancellationToken)
        ?? await Details(Published().Where(p => p.ServiceDate < today).OrderByDescending(p => p.ServiceDate)).FirstOrDefaultAsync(cancellationToken);

    public Task<ProgramDetail?> ByDateAsync(DateOnly date, bool includeDrafts, CancellationToken cancellationToken) =>
        Details((includeDrafts ? db.WeeklyPrograms.AsNoTracking() : Published()).Where(p => p.ServiceDate == date)).SingleOrDefaultAsync(cancellationToken);

    public Task<ProgramDetail?> ByIdAsync(int id, CancellationToken cancellationToken) =>
        Details(db.WeeklyPrograms.AsNoTracking().Where(p => p.Id == id)).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Published programs, newest first (the public archive).</summary>
    public Task<PagedResult<ProgramListItem>> PublishedListAsync(int page, int pageSize, CancellationToken cancellationToken) =>
        ListAsync(Published(), page, pageSize, cancellationToken);

    /// <summary>All programs including drafts, newest first (leaders).</summary>
    public Task<PagedResult<ProgramListItem>> AllAsync(int page, int pageSize, CancellationToken cancellationToken) =>
        ListAsync(db.WeeklyPrograms.AsNoTracking(), page, pageSize, cancellationToken);

    public Task<WeeklyProgram?> GetForEditAsync(int id, CancellationToken cancellationToken) =>
        db.WeeklyPrograms.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<CreateOutcome> CreateAsync(WeeklyProgram program, PdfChange pdf, CancellationToken cancellationToken)
    {
        var written = await WritePdfAsync(program, pdf, cancellationToken);
        var outcome = await store.CreateAsync(program, ImageChange.Keep, DuplicateDate, cancellationToken);
        if (!outcome.Succeeded || outcome.AlreadyExisted)
        {
            Delete(written);
        }

        return outcome;
    }

    public async Task<SaveOutcome<WeeklyProgram>> UpdateAsync(
        int id, byte[] rowVersion, Action<WeeklyProgram> apply, PdfChange pdf, CancellationToken cancellationToken)
    {
        var oldKey = await db.WeeklyPrograms.AsNoTracking().Where(p => p.Id == id).Select(p => p.PdfKey).SingleOrDefaultAsync(cancellationToken);
        var scratch = new WeeklyProgram();
        var written = await WritePdfAsync(scratch, pdf, cancellationToken);
        var outcome = await store.UpdateAsync<WeeklyProgram>(
            id,
            rowVersion,
            p =>
            {
                apply(p);
                if (pdf.Kind != ImageChangeKind.Keep)
                {
                    p.PdfKey = scratch.PdfKey;
                    p.PdfBytes = scratch.PdfBytes;
                }
            },
            ImageChange.Keep,
            DuplicateDate,
            cancellationToken);
        if (!outcome.Succeeded)
        {
            Delete(written);
        }
        else if (pdf.Kind != ImageChangeKind.Keep)
        {
            Delete(oldKey);
        }

        return outcome;
    }

    public async Task<SaveOutcome<WeeklyProgram>> DeleteAsync(int id, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var oldKey = await db.WeeklyPrograms.AsNoTracking().Where(p => p.Id == id).Select(p => p.PdfKey).SingleOrDefaultAsync(cancellationToken);
        var outcome = await store.DeleteAsync<WeeklyProgram>(id, rowVersion, cancellationToken);
        if (outcome.Succeeded)
        {
            Delete(oldKey);
        }

        return outcome;
    }

    /// <summary>The PDF to serve, if the program exists and the viewer may see it.</summary>
    public async Task<(Stream Content, DateOnly ServiceDate)?> OpenPdfAsync(int id, bool includeDrafts, CancellationToken cancellationToken)
    {
        var item = await (includeDrafts ? db.WeeklyPrograms.AsNoTracking() : Published())
            .Where(p => p.Id == id && p.PdfKey != null)
            .Select(p => new { p.PdfKey, p.ServiceDate })
            .SingleOrDefaultAsync(cancellationToken);
        var stream = item is null ? null : documents.OpenRead(item.PdfKey!);
        return stream is null ? null : (stream, item!.ServiceDate);
    }

    private IQueryable<WeeklyProgram> Published() => db.WeeklyPrograms.AsNoTracking().Where(p => !p.IsDraft);

    private static IQueryable<ProgramDetail> Details(IQueryable<WeeklyProgram> query) =>
        query.Select(p => new ProgramDetail(
            p.Id, p.ServiceDate, p.Title, p.Theme, p.Speaker, p.OrderOfService, p.Announcements, p.IsDraft, p.PdfKey, p.PdfBytes, p.UpdatedUtc));

    private static async Task<PagedResult<ProgramListItem>> ListAsync(
        IQueryable<WeeklyProgram> query, int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(p => p.ServiceDate)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new ProgramListItem(
                p.Id, p.ServiceDate, p.Title, p.Theme, p.IsDraft, p.PdfKey != null,
                (p.OrderOfService != null && p.OrderOfService != "") || (p.Announcements != null && p.Announcements != "")))
            .ToListAsync(cancellationToken);
        return new PagedResult<ProgramListItem>(items, page, pageSize, total);
    }

    /// <summary>Writes a replacement PDF and points the program at it. Returns the new key (to clean up on failure).</summary>
    private async Task<string?> WritePdfAsync(WeeklyProgram program, PdfChange pdf, CancellationToken cancellationToken)
    {
        switch (pdf.Kind)
        {
            case ImageChangeKind.Remove:
                program.PdfKey = null;
                program.PdfBytes = null;
                return null;
            case ImageChangeKind.Replace when pdf.Content is { } content:
                var key = FileSystemDocumentStore.NewKey();
                await documents.SaveAsync(key, content, cancellationToken);
                program.PdfKey = key;
                program.PdfBytes = content.LongLength;
                return key;
            default:
                return null;
        }
    }

    private void Delete(string? key)
    {
        if (key is not null)
        {
            documents.Delete(key);
        }
    }
}
