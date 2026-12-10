namespace Church.Core.Security;

/// <summary>Role names. Pages never authorize on these directly — use <see cref="Permissions"/>.</summary>
public static class Roles
{
    public const string Guest = "Guest";
    public const string Member = "Member";
    public const string AttendanceRecorder = "AttendanceRecorder";
    public const string Finance = "Finance";
    public const string SuperUser = "SuperUser";
    public const string Pastor = "Pastor";
    public const string Administrator = "Administrator";

    /// <summary>All roles, lowest to highest.</summary>
    public static readonly IReadOnlyList<string> All =
        [Guest, Member, AttendanceRecorder, Finance, SuperUser, Pastor, Administrator];

    /// <summary>Roles whose holders must use an authenticator app.</summary>
    public static readonly IReadOnlySet<string> RequireTwoFactor =
        new HashSet<string>(StringComparer.Ordinal) { Finance, SuperUser, Pastor, Administrator };

    public static bool IsKnown(string role) => All.Contains(role, StringComparer.Ordinal);

    public static string DisplayName(string role) => role switch
    {
        AttendanceRecorder => "Attendance recorder",
        SuperUser => "Super user",
        _ => role,
    };
}
