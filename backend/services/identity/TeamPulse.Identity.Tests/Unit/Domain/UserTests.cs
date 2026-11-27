using TeamPulse.Identity.Domain.Common;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Tests.Unit.Domain;

/// <summary>
/// The <see cref="User"/> aggregate's rules (research R8, data-model.md section 2 state
/// transitions): plain unit tests, with no host and no database.
/// </summary>
public sealed class UserTests
{
    #region Constants and fields

    /// <summary>A fixed creation time.</summary>
    private static readonly DateTimeOffset Created = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A later change time.</summary>
    private static readonly DateTimeOffset Later = Created.AddHours(1);

    /// <summary>The home team of every test user.</summary>
    private static readonly Guid HomeTeam = Guid.CreateVersion7();

    /// <summary>A team a manager can view.</summary>
    private static readonly Guid TeamA = Guid.CreateVersion7();

    /// <summary>Another team a manager can view.</summary>
    private static readonly Guid TeamB = Guid.CreateVersion7();

    #endregion

    #region Tests

    /// <summary>FR-002: registration always creates an active employee with no managed team.</summary>
    [Fact]
    public void Registration_creates_an_active_employee()
    {
        var user = Employee();

        Assert.Equal(UserRole.Employee, user.Role);
        Assert.Equal(AccountStatus.Active, user.Status);
        Assert.Null(user.ManagedTeamId);
        Assert.Equal(HomeTeam, user.TeamId);
        Assert.Equal(Created, user.CreatedAt);
        Assert.Equal(Created, user.UpdatedAt);
        Assert.Equal(7, user.Id.Version);
        Assert.True(user.CanSignIn);
    }

    /// <summary>A display name must already be trimmed and 1 to 100 characters.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" Ana")]
    [InlineData("Ana ")]
    public void An_invalid_display_name_is_refused(string displayName)
    {
        var error = Assert.Throws<DomainException>(() =>
            User.Register(EmailAddress.Create("ana@corp.com"), displayName, "hash", HomeTeam, Created));

        Assert.Equal(DomainRule.InvalidValue, error.Rule);
    }

    /// <summary>FR-020: a manager needs a managed team.</summary>
    [Fact]
    public void Manager_requires_a_managed_team()
    {
        var user = Employee();

        var error = Assert.Throws<DomainException>(() => user.ChangeRole(UserRole.Manager, null, 1, Later));

        Assert.Equal(DomainRule.ManagedTeamRequired, error.Rule);
        Assert.Equal(UserRole.Employee, user.Role);
    }

    /// <summary>FR-020: promoting an employee to manager sets the managed team and the change time.</summary>
    [Fact]
    public void Employee_to_manager_sets_the_managed_team()
    {
        var user = Employee();

        Assert.True(user.ChangeRole(UserRole.Manager, TeamB, 1, Later));

        Assert.Equal(UserRole.Manager, user.Role);
        Assert.Equal(TeamB, user.ManagedTeamId);
        Assert.Equal(Later, user.UpdatedAt);
    }

    /// <summary>FR-021: manager to manager with another team changes only the team.</summary>
    [Fact]
    public void Manager_to_manager_with_another_team_changes_only_the_team()
    {
        var user = Manager(TeamA);

        Assert.True(user.ChangeRole(UserRole.Manager, TeamB, 1, Later));

        Assert.Equal(UserRole.Manager, user.Role);
        Assert.Equal(TeamB, user.ManagedTeamId);
    }

    /// <summary>FR-020: any role other than manager clears the managed team.</summary>
    [Theory]
    [InlineData("employee")]
    [InlineData("admin")]
    public void Any_other_role_clears_the_managed_team(string role)
    {
        var user = Manager(TeamA);

        Assert.True(user.ChangeRole(UserRole.Parse(role), TeamB, 1, Later));

        Assert.Equal(role, user.Role.Value);
        Assert.Null(user.ManagedTeamId);
    }

    /// <summary>The same role and team again changes nothing, not even the change time.</summary>
    [Fact]
    public void The_same_role_and_team_again_is_no_change()
    {
        var manager = Manager(TeamA);
        var employee = Employee();
        var admin = Administrator();

        Assert.False(manager.ChangeRole(UserRole.Manager, TeamA, 0, Later));
        Assert.False(employee.ChangeRole(UserRole.Employee, TeamB, 0, Later));
        Assert.False(admin.ChangeRole(UserRole.Admin, null, 0, Later));
        Assert.Equal(Created, employee.UpdatedAt);
    }

    /// <summary>The same status again changes nothing.</summary>
    [Fact]
    public void The_same_status_again_is_no_change()
    {
        var admin = Administrator();
        admin.ChangeStatus(AccountStatus.Deactivated, 1, Created);

        Assert.False(Employee().ChangeStatus(AccountStatus.Active, 0, Later));
        Assert.False(admin.ChangeStatus(AccountStatus.Deactivated, 0, Later));
    }

    /// <summary>FR-023: demoting the last active administrator is refused and changes nothing.</summary>
    [Theory]
    [InlineData("employee")]
    [InlineData("manager")]
    public void Demoting_the_last_active_administrator_is_refused(string role)
    {
        var admin = Administrator();

        var error = Assert.Throws<DomainException>(() => admin.ChangeRole(UserRole.Parse(role), TeamA, 0, Later));

        Assert.Equal(DomainRule.LastAdministrator, error.Rule);
        Assert.Equal(User.LastAdministratorDetail, error.Message);
        Assert.True(admin.IsActiveAdministrator);
    }

    /// <summary>FR-023: deactivating the last active administrator is refused.</summary>
    [Fact]
    public void Deactivating_the_last_active_administrator_is_refused()
    {
        var admin = Administrator();

        var error = Assert.Throws<DomainException>(() => admin.ChangeStatus(AccountStatus.Deactivated, 0, Later));

        Assert.Equal(DomainRule.LastAdministrator, error.Rule);
        Assert.Equal(AccountStatus.Active, admin.Status);
    }

    /// <summary>FR-023: an administrator may step down when another active one remains.</summary>
    [Fact]
    public void An_administrator_may_demote_or_deactivate_themselves_when_another_active_one_remains()
    {
        Assert.True(Administrator().ChangeRole(UserRole.Employee, null, otherActiveAdministrators: 1, Later));
        Assert.True(Administrator().ChangeStatus(AccountStatus.Deactivated, otherActiveAdministrators: 1, Later));
    }

    /// <summary>A deactivated administrator doesn't count as active, so changing one never removes an active one.</summary>
    [Fact]
    public void A_deactivated_administrator_does_not_count_as_active()
    {
        var demoted = Administrator();
        demoted.ChangeStatus(AccountStatus.Deactivated, 1, Created);
        var reactivated = Administrator();
        reactivated.ChangeStatus(AccountStatus.Deactivated, 1, Created);

        Assert.False(demoted.IsActiveAdministrator);
        Assert.False(demoted.CanSignIn);
        Assert.True(demoted.ChangeRole(UserRole.Employee, null, 0, Later));
        Assert.True(reactivated.ChangeStatus(AccountStatus.Active, 0, Later));
    }

    /// <summary>Promotion to administrator never removes one, so it is always allowed.</summary>
    [Fact]
    public void Promoting_to_administrator_is_always_allowed()
    {
        Assert.True(Employee().ChangeRole(UserRole.Admin, null, otherActiveAdministrators: 0, Later));
    }

    /// <summary>A replaced hash updates the change time.</summary>
    [Fact]
    public void Replacing_the_password_hash_updates_the_change_time()
    {
        var user = Employee();

        user.ReplacePasswordHash("stronger", Later);

        Assert.Equal("stronger", user.PasswordHash);
        Assert.Equal(Later, user.UpdatedAt);
    }

    #endregion

    #region Private methods

    /// <summary>A freshly registered employee.</summary>
    private static User Employee() => User.Register(EmailAddress.Create("ana@corp.com"), "Ana", "hash", HomeTeam, Created);

    /// <summary>A manager of <paramref name="managedTeam"/>.</summary>
    private static User Manager(Guid managedTeam)
    {
        var user = Employee();
        user.ChangeRole(UserRole.Manager, managedTeam, 1, Created);
        return user;
    }

    /// <summary>An active administrator.</summary>
    private static User Administrator() =>
        User.CreateAdministrator(EmailAddress.Create("admin@corp.com"), "Administrator", "hash", HomeTeam, Created);

    #endregion
}
