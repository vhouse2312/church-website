using Church.Core.Entities;
using Church.Core.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

public sealed record RegistrationRequest(string FirstName, string LastName, string Email, string Password);

public sealed record RegistrationResult(ApplicationUser? User, bool DuplicateEmail, IReadOnlyList<IdentityError> Errors)
{
    public bool Succeeded => User is not null;
}

public sealed class RegistrationService(ChurchDbContext db, UserManager<ApplicationUser> userManager, TimeProvider timeProvider)
{
    private static readonly HashSet<string> DuplicateCodes = new(StringComparer.Ordinal)
    {
        nameof(IdentityErrorDescriber.DuplicateEmail),
        nameof(IdentityErrorDescriber.DuplicateUserName),
    };

    /// <summary>Creates the account and adds it to Guest in one transaction.</summary>
    public async Task<RegistrationResult> RegisterAsync(RegistrationRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            CreatedUtc = timeProvider.GetUtcNow().UtcDateTime,
            ApprovalStatus = ApprovalStatus.Pending,
        };

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var created = await userManager.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                var duplicate = created.Errors.Any(e => DuplicateCodes.Contains(e.Code));
                return new RegistrationResult(null, duplicate, duplicate ? [] : [.. created.Errors]);
            }

            var role = await userManager.AddToRoleAsync(user, Roles.Guest);
            if (!role.Succeeded)
            {
                return new RegistrationResult(null, false, [.. role.Errors]);
            }

            await transaction.CommitAsync(cancellationToken);
            return new RegistrationResult(user, false, []);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Two sign-ups with the same email at the same moment: the unique index wins.
            return new RegistrationResult(null, true, []);
        }
    }

    public static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 };
}
