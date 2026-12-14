using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record MessageListItem(int Id, MessageKind Kind, string Name, string? Preview, DateOnly? VisitDate, DateTime CreatedUtc, DateTime? HandledUtc);

/// <summary>Messages from the public contact and plan-a-visit forms, and the leaders' inbox.</summary>
public sealed class MessageService(ChurchDbContext db, ICurrentUser currentUser, TimeProvider clock)
{
    /// <summary>Saves a message. A repeated submit of the same form (same RequestId) is ignored.</summary>
    public async Task SubmitAsync(VisitorMessage message, CancellationToken cancellationToken)
    {
        if (await db.VisitorMessages.AnyAsync(m => m.RequestId == message.RequestId, cancellationToken))
        {
            return;
        }

        message.CreatedUtc = clock.GetUtcNow().UtcDateTime;
        db.VisitorMessages.Add(message);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex))
        {
            // The same form arrived twice at once; the first copy was saved.
            db.Entry(message).State = EntityState.Detached;
        }
    }

    public async Task<PagedResult<MessageListItem>> InboxAsync(bool handled, int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var query = db.VisitorMessages.AsNoTracking().Where(m => (m.HandledUtc != null) == handled);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query.OrderByDescending(m => m.CreatedUtc).ThenByDescending(m => m.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new { m.Id, m.Kind, m.Name, m.Message, m.VisitDate, m.CreatedUtc, m.HandledUtc })
            .ToListAsync(cancellationToken);
        var items = rows.Select(m => new MessageListItem(m.Id, m.Kind, m.Name, Preview(m.Message), m.VisitDate, m.CreatedUtc, m.HandledUtc)).ToList();
        return new PagedResult<MessageListItem>(items, page, pageSize, total);
    }

    public Task<int> UnhandledCountAsync(CancellationToken cancellationToken) =>
        db.VisitorMessages.CountAsync(m => m.HandledUtc == null, cancellationToken);

    public Task<VisitorMessage?> GetAsync(int id, CancellationToken cancellationToken) =>
        db.VisitorMessages.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    /// <summary>Marks a message handled (or not). Returns false if it is gone.</summary>
    public async Task<bool> SetHandledAsync(int id, bool handled, CancellationToken cancellationToken)
    {
        var message = await db.VisitorMessages.SingleOrDefaultAsync(m => m.Id == id, cancellationToken);
        if (message is null)
        {
            return false;
        }

        // Marking handled twice keeps the first person's name: no conflict to resolve.
        if (handled && message.HandledUtc is null)
        {
            message.HandledUtc = clock.GetUtcNow().UtcDateTime;
            message.HandledByName = currentUser.UserName;
        }
        else if (!handled)
        {
            message.HandledUtc = null;
            message.HandledByName = null;
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
        await db.VisitorMessages.Where(m => m.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    private static string? Preview(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : text.Length <= 120 ? text : text[..120].TrimEnd() + "…";
}
