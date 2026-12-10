using Church.Core.Security;

namespace Church.Tests;

public class RoleGrantPolicyTests
{
    private static RoleChangeDecision Evaluate(
        string[] actorRoles,
        string[] current,
        string[] proposed,
        int adminCount = 2,
        string actorId = "actor",
        string targetId = "target") =>
        RoleGrantPolicy.Evaluate(new RoleChangeRequest(actorId, actorRoles, targetId, current, proposed, adminCount));

    [Fact]
    public void Nobody_can_change_their_own_roles()
    {
        var decision = Evaluate([Roles.Administrator], [Roles.Administrator], [Roles.Administrator, Roles.Finance],
            actorId: "same", targetId: "same");

        Assert.False(decision.Allowed);
        Assert.Contains(decision.Errors, e => e.Contains("own roles"));
    }

    [Theory]
    [InlineData(Roles.Pastor)]
    [InlineData(Roles.Administrator)]
    [InlineData(Roles.Finance)]
    [InlineData(Roles.SuperUser)]
    public void Administrator_can_grant_any_role(string role)
    {
        var decision = Evaluate([Roles.Administrator], [Roles.Member], [Roles.Member, role]);

        Assert.True(decision.Allowed);
        Assert.Equal([role], decision.Added);
    }

    [Theory]
    [InlineData(Roles.Member)]
    [InlineData(Roles.AttendanceRecorder)]
    [InlineData(Roles.Finance)]
    [InlineData(Roles.SuperUser)]
    public void Pastor_can_grant_pastor_grantable_roles(string role)
    {
        var decision = Evaluate([Roles.Pastor], [Roles.Guest], [Roles.Guest, role]);

        Assert.True(decision.Allowed);
    }

    [Theory]
    [InlineData(Roles.Pastor)]
    [InlineData(Roles.Administrator)]
    public void Pastor_cannot_grant_pastor_or_administrator(string role)
    {
        var decision = Evaluate([Roles.Pastor], [Roles.Member], [Roles.Member, role]);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public void Pastor_cannot_remove_another_pastor_role()
    {
        var decision = Evaluate([Roles.Pastor], [Roles.Member, Roles.Pastor], [Roles.Member]);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public void Non_admin_cannot_change_an_administrators_roles()
    {
        var decision = Evaluate([Roles.Pastor], [Roles.Administrator, Roles.Member], [Roles.Administrator, Roles.Member, Roles.Finance]);

        Assert.False(decision.Allowed);
        Assert.Contains(decision.Errors, e => e.Contains("Administrator's roles"));
    }

    [Fact]
    public void SuperUser_can_promote_guest_to_member()
    {
        var decision = Evaluate([Roles.SuperUser, Roles.Member], [Roles.Guest], [Roles.Member]);

        Assert.True(decision.Allowed);
        Assert.Equal([Roles.Member], decision.Added);
        Assert.Equal([Roles.Guest], decision.Removed);
    }

    [Theory]
    [InlineData(new[] { Roles.Guest }, new[] { Roles.Member, Roles.Finance })]
    [InlineData(new[] { Roles.Member }, new[] { Roles.Member, Roles.AttendanceRecorder })]
    [InlineData(new[] { Roles.Member }, new[] { Roles.Guest })]
    [InlineData(new[] { Roles.Guest }, new[] { Roles.Guest, Roles.Member })]
    public void SuperUser_cannot_do_anything_else(string[] current, string[] proposed)
    {
        var decision = Evaluate([Roles.SuperUser], current, proposed);

        Assert.False(decision.Allowed);
    }

    [Theory]
    [InlineData(Roles.Member)]
    [InlineData(Roles.Finance)]
    [InlineData(Roles.AttendanceRecorder)]
    [InlineData(Roles.Guest)]
    public void Roles_without_manage_users_cannot_change_roles(string actorRole)
    {
        var decision = Evaluate([actorRole], [Roles.Guest], [Roles.Member]);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public void Last_administrator_cannot_be_demoted()
    {
        var decision = Evaluate([Roles.Administrator], [Roles.Administrator], [Roles.Member], adminCount: 1);

        Assert.False(decision.Allowed);
        Assert.Contains(decision.Errors, e => e.Contains("last Administrator"));
    }

    [Fact]
    public void Administrator_can_be_demoted_when_another_exists()
    {
        var decision = Evaluate([Roles.Administrator], [Roles.Administrator], [Roles.Member], adminCount: 2);

        Assert.True(decision.Allowed);
    }

    [Fact]
    public void Empty_role_set_is_rejected()
    {
        var decision = Evaluate([Roles.Administrator], [Roles.Member], []);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public void Unknown_role_is_rejected()
    {
        var decision = Evaluate([Roles.Administrator], [Roles.Member], [Roles.Member, "Bishop"]);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public void No_change_is_allowed_but_has_no_changes()
    {
        var decision = Evaluate([Roles.Pastor], [Roles.Member], [Roles.Member]);

        Assert.True(decision.Allowed);
        Assert.False(decision.HasChanges);
    }

    [Fact]
    public void Editable_roles_for_superuser_only_on_guests()
    {
        Assert.Equal(2, RoleGrantPolicy.EditableRoles([Roles.SuperUser], [Roles.Guest]).Count);
        Assert.Empty(RoleGrantPolicy.EditableRoles([Roles.SuperUser], [Roles.Member]));
        Assert.Empty(RoleGrantPolicy.EditableRoles([Roles.Pastor], [Roles.Administrator]));
        Assert.Equal(Roles.All.Count, RoleGrantPolicy.EditableRoles([Roles.Administrator], [Roles.Administrator]).Count);
    }
}
