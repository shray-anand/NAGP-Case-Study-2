using TeamPulse.Identity.Admin;

namespace TeamPulse.Identity.Tests.Unit;

/// <summary>Role and status changes (research R8, data-model.md section 2 state transitions).</summary>
public sealed class AdminChangeRulesTests
{
    private static readonly Guid TeamA = Guid.CreateVersion7();
    private static readonly Guid TeamB = Guid.CreateVersion7();

    private static readonly AccountState Employee = new("employee", null, "active");
    private static readonly AccountState Manager = new("manager", TeamA, "active");
    private static readonly AccountState ActiveAdmin = new("admin", null, "active");
    private static readonly AccountState DeactivatedAdmin = new("admin", null, "deactivated");

    [Fact]
    public void Manager_requires_a_managed_team()
    {
        var decision = AdminChangeRules.DecideRole(Employee, "manager", managedTeamId: null, otherActiveAdmins: 1);

        Assert.Equal(ChangeOutcome.ManagedTeamRequired, decision.Outcome);
    }

    [Fact]
    public void Employee_to_manager_sets_the_managed_team()
    {
        var decision = AdminChangeRules.DecideRole(Employee, "manager", TeamB, otherActiveAdmins: 1);

        Assert.Equal(ChangeOutcome.Changed, decision.Outcome);
        Assert.Equal(new AccountState("manager", TeamB, "active"), decision.After);
    }

    [Fact]
    public void Manager_to_manager_with_another_team_changes_only_the_team()
    {
        var decision = AdminChangeRules.DecideRole(Manager, "manager", TeamB, otherActiveAdmins: 1);

        Assert.Equal(ChangeOutcome.Changed, decision.Outcome);
        Assert.Equal(TeamB, decision.After.ManagedTeamId);
    }

    [Theory]
    [InlineData("employee")]
    [InlineData("admin")]
    public void Any_other_role_clears_the_managed_team(string role)
    {
        var decision = AdminChangeRules.DecideRole(Manager, role, TeamB, otherActiveAdmins: 1);

        Assert.Equal(ChangeOutcome.Changed, decision.Outcome);
        Assert.Equal(role, decision.After.Role);
        Assert.Null(decision.After.ManagedTeamId);
    }

    [Fact]
    public void The_same_role_and_team_again_is_no_change()
    {
        Assert.Equal(ChangeOutcome.NoChange, AdminChangeRules.DecideRole(Manager, "manager", TeamA, 0).Outcome);
        Assert.Equal(ChangeOutcome.NoChange, AdminChangeRules.DecideRole(Employee, "employee", TeamB, 0).Outcome);
        Assert.Equal(ChangeOutcome.NoChange, AdminChangeRules.DecideRole(ActiveAdmin, "admin", null, 0).Outcome);
    }

    [Fact]
    public void The_same_status_again_is_no_change()
    {
        Assert.Equal(ChangeOutcome.NoChange, AdminChangeRules.DecideStatus(Employee, "active", 0).Outcome);
        Assert.Equal(ChangeOutcome.NoChange, AdminChangeRules.DecideStatus(DeactivatedAdmin, "deactivated", 0).Outcome);
    }

    [Theory]
    [InlineData("employee")]
    [InlineData("manager")]
    public void Demoting_the_last_active_administrator_is_refused(string role)
    {
        var decision = AdminChangeRules.DecideRole(ActiveAdmin, role, TeamA, otherActiveAdmins: 0);

        Assert.Equal(ChangeOutcome.LastAdministrator, decision.Outcome);
    }

    [Fact]
    public void Deactivating_the_last_active_administrator_is_refused()
    {
        Assert.Equal(ChangeOutcome.LastAdministrator, AdminChangeRules.DecideStatus(ActiveAdmin, "deactivated", 0).Outcome);
    }

    [Fact]
    public void An_administrator_may_demote_or_deactivate_themselves_when_another_active_one_remains()
    {
        Assert.Equal(ChangeOutcome.Changed, AdminChangeRules.DecideRole(ActiveAdmin, "employee", null, otherActiveAdmins: 1).Outcome);
        Assert.Equal(ChangeOutcome.Changed, AdminChangeRules.DecideStatus(ActiveAdmin, "deactivated", otherActiveAdmins: 1).Outcome);
    }

    [Fact]
    public void A_deactivated_administrator_does_not_count_as_active()
    {
        Assert.False(AdminChangeRules.IsActiveAdministrator(DeactivatedAdmin));
        Assert.True(AdminChangeRules.IsActiveAdministrator(ActiveAdmin));

        // Demoting or reactivating a deactivated administrator never removes an active one.
        Assert.Equal(ChangeOutcome.Changed, AdminChangeRules.DecideRole(DeactivatedAdmin, "employee", null, 0).Outcome);
        Assert.Equal(ChangeOutcome.Changed, AdminChangeRules.DecideStatus(DeactivatedAdmin, "active", 0).Outcome);
    }

    [Fact]
    public void Promoting_to_administrator_is_always_allowed()
    {
        Assert.Equal(ChangeOutcome.Changed, AdminChangeRules.DecideRole(Employee, "admin", null, otherActiveAdmins: 0).Outcome);
    }
}
