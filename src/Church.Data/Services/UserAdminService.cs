using System.Data;
using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Core.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Church.Data.Services;

public sealed record UserListItem(
    string Id,
    string FirstName,
    string LastName,
    string? Email,
    bool EmailConfirmed,
    ApprovalStatus Status,
    DateTime CreatedUtc,
    bool HasPhoto,
    IReadOnlyList<string> Roles,
    byte[] RowVersion)
{
    public string FullName => $"{FirstName} {LastName}".Trim();
}

public sealed record UserRolesDetail(
    string Id,
    string FullName,
    string? Email,
    ApprovalStatus Status,
    bool HasPhoto,
    bool TwoFactorEnabled,
    IReadOnlyList<string> Roles,
    byte[] RowVersion);

public sealed class UserAdminService(
    ChurchDbContext db,
    UserManager<ApplicationUser> userManager,
    AuditService audit,
    IPhotoStore photoStore,
    ILogger<UserAdminService> logger)
{
    public const string RolesField = "Roles";

    private static readonly string AdministratorRoleId = ChurchDbContext.RoleIds[Roles.Administrator];

    public async Task<IReadOnlyList<UserListItem>> ApprovalQueueAsync(CancellationToken cancellationToken) =>
        await Project(db.Users.AsNoTracking()
                .Where(u => u.EmailConfirmed && u.ApprovalStatus == ApprovalStatus.Pending)
                .OrderBy(u => u.CreatedUtc))
            .ToListAsync(cancellationToken);

    public async Task<PagedResult<UserListItem>> SearchAsync(string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        (page, pageSize) = Paging.Clamp(page, pageSize);
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            users = users.Where(u => u.FirstName.Contains(term) || u.LastName.Contains(term) || (u.Email != null && u.Email.Contains(term)));
        }

        var total = await users.CountAsync(cancellationToken);
        var items = await Project(users.OrderBy(u => u.LastName).ThenBy(u => u.FirstName).ThenBy(u => u.Id)
                .Skip((page - 1) * pageSize).Take(pageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<UserListItem>(items, page, pageSize, total);
    }

    public async Task<UserRolesDetail?> GetAsync(string userId, CancellationToken cancellationToken) =>
        await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserRolesDetail(
                u.Id,
                (u.FirstName + " " + u.LastName).Trim(),
                u.Email,
                u.ApprovalStatus,
                u.PhotoKey != null,
                u.TwoFactorEnabled,
                db.UserRoles.Where(ur => ur.UserId == u.Id)
                    .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
                    .ToList(),
                u.RowVersion))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Roles as stored in the database (never trust a possibly stale cookie for grants).</summary>
    public async Task<IReadOnlyList<string>> RolesOfAsync(string userId, CancellationToken cancellationToken) =>
        await db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Replaces the target's roles after checking <see cref="RoleGrantPolicy"/>. Runs in a serializable
    /// transaction so two leaders can't demote the last two Administrators at the same time.
    /// </summary>
    public async Task<SaveOutcome<UserRolesDetail>> ChangeRolesAsync(
        string actorId,
        string targetId,
        IReadOnlyCollection<string> newRoles,
        byte[] rowVersion,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var target = await db.Users.SingleOrDefaultAsync(u => u.Id == targetId, cancellationToken);
        if (target is null)
        {
            return SaveOutcome<UserRolesDetail>.Failed("That user no longer exists.");
        }

        if (!target.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            await transaction.RollbackAsync(cancellationToken);
            return await ConflictAsync(targetId, cancellationToken);
        }

        var actorRoles = await RolesOfAsync(actorId, cancellationToken);
        var currentRoles = await RolesOfAsync(targetId, cancellationToken);
        var adminCount = await db.UserRoles.CountAsync(
            ur => ur.RoleId == AdministratorRoleId, cancellationToken);

        var decision = RoleGrantPolicy.Evaluate(
            new RoleChangeRequest(actorId, actorRoles, targetId, currentRoles, newRoles, adminCount));
        if (!decision.Allowed)
        {
            return SaveOutcome<UserRolesDetail>.Failed([.. decision.Errors]);
        }

        if (!decision.HasChanges)
        {
            return SaveOutcome<UserRolesDetail>.Success();
        }

        var errors = new List<string>();
        if (decision.Removed.Count > 0)
        {
            errors.AddRange(Describe(await userManager.RemoveFromRolesAsync(target, decision.Removed)));
        }

        if (errors.Count == 0 && decision.Added.Count > 0)
        {
            errors.AddRange(Describe(await userManager.AddToRolesAsync(target, decision.Added)));
        }

        if (errors.Count > 0)
        {
            return SaveOutcome<UserRolesDetail>.Failed([.. errors]);
        }

        var proposed = currentRoles.Except(decision.Removed).Concat(decision.Added).ToList();
        if (target.ApprovalStatus != ApprovalStatus.Approved && !proposed.SequenceEqual([Roles.Guest]))
        {
            target.ApprovalStatus = ApprovalStatus.Approved;
        }

        audit.Record(nameof(ApplicationUser), targetId, RolesField, FormatRoles(currentRoles), FormatRoles(proposed));

        // New security stamp → the target's cookie is re-validated and picks up the new roles.
        errors.AddRange(Describe(await userManager.UpdateSecurityStampAsync(target)));
        if (errors.Count > 0)
        {
            return SaveOutcome<UserRolesDetail>.Failed([.. errors]);
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Roles of {TargetId} changed by {ActorId}: +[{Added}] -[{Removed}]",
            targetId, actorId, string.Join(",", decision.Added), string.Join(",", decision.Removed));
        return SaveOutcome<UserRolesDetail>.Success();
    }

    /// <summary>Approve a pending guest: Guest → Member.</summary>
    public Task<SaveOutcome<UserRolesDetail>> ApproveAsync(string actorId, string targetId, byte[] rowVersion, CancellationToken cancellationToken) =>
        ChangeRolesAsync(actorId, targetId, [Roles.Member], rowVersion, cancellationToken);

    /// <summary>Decline a pending guest: they stay a Guest and leave the queue.</summary>
    public async Task<SaveOutcome<UserRolesDetail>> DeclineAsync(string targetId, byte[] rowVersion, CancellationToken cancellationToken)
    {
        var target = await db.Users.SingleOrDefaultAsync(u => u.Id == targetId, cancellationToken);
        if (target is null || target.ApprovalStatus != ApprovalStatus.Pending)
        {
            return SaveOutcome<UserRolesDetail>.Failed("That request has already been handled.");
        }

        db.Entry(target).Property(u => u.RowVersion).OriginalValue = rowVersion;
        target.ApprovalStatus = ApprovalStatus.Declined;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return await ConflictAsync(targetId, cancellationToken);
        }

        return SaveOutcome<UserRolesDetail>.Success();
    }

    public async Task<bool> RemovePhotoAsync(string targetId, CancellationToken cancellationToken)
    {
        var target = await db.Users.SingleOrDefaultAsync(u => u.Id == targetId, cancellationToken);
        if (target?.PhotoKey is null)
        {
            return false;
        }

        var key = target.PhotoKey;
        target.PhotoKey = null;
        await db.SaveChangesAsync(cancellationToken);
        photoStore.Delete(key);
        return true;
    }

    /// <summary>
    /// First-run setup: when no Administrator exists yet, the confirmed account whose email matches
    /// the configured bootstrap email becomes Administrator. Does nothing once any Administrator exists.
    /// </summary>
    public async Task<bool> TryBootstrapAdministratorAsync(ApplicationUser user, string? bootstrapEmail, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(bootstrapEmail) || !user.EmailConfirmed
            || !string.Equals(user.Email, bootstrapEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var adminExists = await db.UserRoles.AnyAsync(
            ur => ur.RoleId == AdministratorRoleId, cancellationToken);
        if (adminExists)
        {
            return false;
        }

        var before = await userManager.GetRolesAsync(user);
        var add = new[] { Roles.Member, Roles.Administrator }.Except(before).ToList();
        var remove = before.Where(r => r == Roles.Guest).ToList();
        if (remove.Count > 0)
        {
            await userManager.RemoveFromRolesAsync(user, remove);
        }

        await userManager.AddToRolesAsync(user, add);
        user.ApprovalStatus = ApprovalStatus.Approved;
        audit.Record(nameof(ApplicationUser), user.Id, RolesField, FormatRoles(before),
            FormatRoles(before.Except(remove).Concat(add)));
        await userManager.UpdateSecurityStampAsync(user);
        await transaction.CommitAsync(cancellationToken);
        logger.LogWarning("Bootstrap: {UserId} was made the first Administrator.", user.Id);
        return true;
    }

    public static string FormatRoles(IEnumerable<string> roles) =>
        string.Join(", ", roles.OrderBy(RoleGrantPolicy.RoleOrder));

    private async Task<SaveOutcome<UserRolesDetail>> ConflictAsync(string targetId, CancellationToken cancellationToken)
    {
        var current = await GetAsync(targetId, cancellationToken);
        var info = await audit.LastWriterAsync(nameof(ApplicationUser), targetId, cancellationToken);
        return current is null
            ? SaveOutcome<UserRolesDetail>.Failed("That user no longer exists.")
            : SaveOutcome<UserRolesDetail>.Conflicted(current, info);
    }

    private IQueryable<UserListItem> Project(IQueryable<ApplicationUser> users) =>
        users.Select(u => new UserListItem(
            u.Id,
            u.FirstName,
            u.LastName,
            u.Email,
            u.EmailConfirmed,
            u.ApprovalStatus,
            u.CreatedUtc,
            u.PhotoKey != null,
            db.UserRoles.Where(ur => ur.UserId == u.Id)
                .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
                .ToList(),
            u.RowVersion));

    private static IEnumerable<string> Describe(IdentityResult result) =>
        result.Succeeded ? [] : result.Errors.Select(e => e.Description);
}
