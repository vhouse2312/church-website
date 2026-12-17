using Church.Core.Security;

namespace Church.Tests;

public class PermissionsTests
{
    [Fact]
    public void Every_permission_maps_to_known_roles()
    {
        foreach (var (permission, roles) in Permissions.RolesFor)
        {
            Assert.NotEmpty(roles);
            Assert.All(roles, r => Assert.True(Roles.IsKnown(r), $"{permission} uses unknown role {r}"));
        }
    }

    [Theory]
    [InlineData(Roles.Guest, Permissions.ViewMembersArea, false)]
    [InlineData(Roles.Member, Permissions.ViewMembersArea, true)]
    [InlineData(Roles.AttendanceRecorder, Permissions.ViewMembersArea, false)]
    [InlineData(Roles.AttendanceRecorder, Permissions.EnterAttendance, true)]
    [InlineData(Roles.Member, Permissions.EnterAttendance, false)]
    [InlineData(Roles.Finance, Permissions.ManageFinancialDisclosure, true)]
    [InlineData(Roles.Pastor, Permissions.ManageFinancialDisclosure, false)]
    [InlineData(Roles.Pastor, Permissions.ManageGiving, true)]
    [InlineData(Roles.SuperUser, Permissions.ManageGiving, false)]
    [InlineData(Roles.SuperUser, Permissions.ManageUsers, true)]
    [InlineData(Roles.Pastor, Permissions.ViewAuditLog, true)]
    [InlineData(Roles.SuperUser, Permissions.ViewAuditLog, false)]
    [InlineData(Roles.Administrator, Permissions.ViewAuditLog, true)]
    [InlineData(Roles.Administrator, Permissions.ManageSystemSettings, true)]
    [InlineData(Roles.Pastor, Permissions.ViewPastorPrayerRequests, true)]
    [InlineData(Roles.Administrator, Permissions.ViewPastorPrayerRequests, false)]
    [InlineData(Roles.SuperUser, Permissions.ViewPastorPrayerRequests, false)]
    [InlineData(Roles.Member, Permissions.ViewAttendanceTrends, true)]
    public void Role_permission_matrix(string role, string permission, bool expected) =>
        Assert.Equal(expected, Permissions.Grants([role], permission));
}
