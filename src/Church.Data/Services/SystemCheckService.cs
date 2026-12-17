using Church.Core.Security;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record DatabaseCheck(bool Connected, IReadOnlyList<string> PendingMigrations, int Administrators, int SampleRecords, string? Error);

/// <summary>Database side of Admin → System check (go-live readiness).</summary>
public sealed class SystemCheckService(ChurchDbContext db)
{
    public async Task<DatabaseCheck> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            var pending = db.Database.IsRelational()
                ? (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList()
                : [];
            var adminRole = await db.Roles.Where(r => r.Name == Roles.Administrator).Select(r => r.Id).SingleOrDefaultAsync(cancellationToken);
            var admins = await db.UserRoles.CountAsync(ur => ur.RoleId == adminRole, cancellationToken);
            var samples = await db.SampleRecords.CountAsync(cancellationToken);
            return new DatabaseCheck(true, pending, admins, samples, null);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.SqlClient.SqlException or DbUpdateException)
        {
            return new DatabaseCheck(false, [], 0, 0, ex.GetBaseException().Message);
        }
    }
}
