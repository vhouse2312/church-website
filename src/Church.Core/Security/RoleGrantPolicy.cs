namespace Church.Core.Security;

public sealed record RoleChangeRequest(
    string ActorId,
    IReadOnlyCollection<string> ActorRoles,
    string TargetId,
    IReadOnlyCollection<string> CurrentRoles,
    IReadOnlyCollection<string> NewRoles,
    int AdministratorCount);

public sealed record RoleChangeDecision(IReadOnlyList<string> Errors, IReadOnlyList<string> Added, IReadOnlyList<string> Removed)
{
    public bool Allowed => Errors.Count == 0;
    public bool HasChanges => Added.Count > 0 || Removed.Count > 0;
}

/// <summary>
/// Who may grant which roles. Admin grants any role. Pastor grants Guest, Member, AttendanceRecorder,
/// Finance, SuperUser. SuperUser may only promote Guest → Member. Nobody changes their own roles.
/// The last Administrator cannot be removed or demoted.
/// </summary>
public static class RoleGrantPolicy
{
    public static readonly IReadOnlySet<string> PastorGrantable = new HashSet<string>(StringComparer.Ordinal)
    {
        Roles.Guest, Roles.Member, Roles.AttendanceRecorder, Roles.Finance, Roles.SuperUser,
    };

    /// <summary>Roles the actor may add or remove on the given target (used to enable checkboxes).</summary>
    public static IReadOnlySet<string> EditableRoles(IReadOnlyCollection<string> actorRoles, IReadOnlyCollection<string> targetRoles)
    {
        if (actorRoles.Contains(Roles.Administrator))
        {
            return new HashSet<string>(Roles.All, StringComparer.Ordinal);
        }

        if (targetRoles.Contains(Roles.Administrator))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        if (actorRoles.Contains(Roles.Pastor))
        {
            return PastorGrantable;
        }

        if (actorRoles.Contains(Roles.SuperUser) && IsGuestOnly(targetRoles))
        {
            return new HashSet<string>(StringComparer.Ordinal) { Roles.Guest, Roles.Member };
        }

        return new HashSet<string>(StringComparer.Ordinal);
    }

    public static RoleChangeDecision Evaluate(RoleChangeRequest request)
    {
        var current = Normalize(request.CurrentRoles);
        var proposed = Normalize(request.NewRoles);
        var added = proposed.Except(current).OrderBy(RoleOrder).ToList();
        var removed = current.Except(proposed).OrderBy(RoleOrder).ToList();
        var errors = new List<string>();

        if (string.Equals(request.ActorId, request.TargetId, StringComparison.Ordinal))
        {
            errors.Add("You can't change your own roles.");
            return new RoleChangeDecision(errors, added, removed);
        }

        foreach (var unknown in proposed.Where(r => !Roles.IsKnown(r)))
        {
            errors.Add($"Unknown role \"{unknown}\".");
        }

        if (proposed.Count == 0)
        {
            errors.Add("A user must have at least one role.");
        }

        if (errors.Count > 0 || (added.Count == 0 && removed.Count == 0))
        {
            return new RoleChangeDecision(errors, added, removed);
        }

        var actor = request.ActorRoles;
        if (actor.Contains(Roles.Administrator))
        {
            // Administrators may grant or remove any role.
        }
        else if (current.Contains(Roles.Administrator))
        {
            errors.Add("Only an Administrator can change an Administrator's roles.");
        }
        else if (actor.Contains(Roles.Pastor))
        {
            foreach (var role in added.Concat(removed).Where(r => !PastorGrantable.Contains(r)))
            {
                errors.Add($"You can't grant or remove the {Roles.DisplayName(role)} role.");
            }
        }
        else if (actor.Contains(Roles.SuperUser))
        {
            var isPromotion = IsGuestOnly(current) && proposed.SetEquals([Roles.Member]);
            if (!isPromotion)
            {
                errors.Add("Super users can only promote a Guest to Member.");
            }
        }
        else
        {
            errors.Add("You don't have permission to change roles.");
        }

        if (removed.Contains(Roles.Administrator) && request.AdministratorCount <= 1)
        {
            errors.Add("The last Administrator can't be removed or demoted.");
        }

        return new RoleChangeDecision(errors, added, removed);
    }

    public static int RoleOrder(string role)
    {
        var index = Roles.All.ToList().IndexOf(role);
        return index < 0 ? int.MaxValue : index;
    }

    private static bool IsGuestOnly(IReadOnlyCollection<string> roles) =>
        roles.Count == 1 && roles.Contains(Roles.Guest);

    private static HashSet<string> Normalize(IEnumerable<string> roles) =>
        new(roles.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()), StringComparer.Ordinal);
}
