namespace Church.Core.Security;

/// <summary>
/// Permission names double as authorization policy names. Pages authorize on these, never on role names.
/// </summary>
public static class Permissions
{
    public const string ViewMembersArea = "ViewMembersArea";
    public const string ViewFinancialDisclosure = "ViewFinancialDisclosure";
    public const string ViewAttendanceTrends = "ViewAttendanceTrends";
    public const string EnterAttendance = "EnterAttendance";
    public const string ManageContent = "ManageContent";
    public const string ManageSite = "ManageSite";
    public const string ManageFinancialDisclosure = "ManageFinancialDisclosure";
    public const string ManageGiving = "ManageGiving";
    public const string ManageUsers = "ManageUsers";
    public const string ViewAuditLog = "ViewAuditLog";
    public const string ManageSystemSettings = "ManageSystemSettings";
    public const string ViewPastorPrayerRequests = "ViewPastorPrayerRequests";

    private static readonly string[] MembersAndUp =
        [Roles.Member, Roles.Finance, Roles.SuperUser, Roles.Pastor, Roles.Administrator];

    private static readonly string[] Leaders = [Roles.SuperUser, Roles.Pastor, Roles.Administrator];

    /// <summary>Which roles hold each permission.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> RolesFor =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            [ViewMembersArea] = MembersAndUp,
            [ViewFinancialDisclosure] = MembersAndUp,
            [ViewAttendanceTrends] = MembersAndUp,
            [EnterAttendance] = [Roles.AttendanceRecorder, Roles.SuperUser, Roles.Pastor, Roles.Administrator],
            [ManageContent] = Leaders,
            [ManageSite] = Leaders,
            [ManageFinancialDisclosure] = [Roles.Finance, Roles.Administrator],
            [ManageGiving] = [Roles.Finance, Roles.Pastor, Roles.Administrator],
            [ManageUsers] = Leaders,
            [ViewAuditLog] = [Roles.Pastor, Roles.Administrator],
            [ManageSystemSettings] = [Roles.Administrator],
            [ViewPastorPrayerRequests] = [Roles.Pastor],
        };

    public static IEnumerable<string> All => RolesFor.Keys;

    public static bool Grants(IEnumerable<string> userRoles, string permission) =>
        RolesFor.TryGetValue(permission, out var roles) && userRoles.Any(r => roles.Contains(r, StringComparer.Ordinal));
}
