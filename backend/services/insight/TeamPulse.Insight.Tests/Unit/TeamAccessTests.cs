using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Insight.Application.Privacy;

namespace TeamPulse.Insight.Tests.Unit;

/// <summary>Who may read a team's analytics (data-model.md section 8 <c>TeamAccess</c>, task T031, FR-009, FR-012).</summary>
public sealed class TeamAccessTests
{
    #region Constants and fields

    /// <summary>The caller's own team.</summary>
    private static readonly Guid Own = Guid.NewGuid();

    /// <summary>A manager's managed team.</summary>
    private static readonly Guid Managed = Guid.NewGuid();

    /// <summary>Another existing team.</summary>
    private static readonly Guid Other = Guid.NewGuid();

    #endregion

    #region Tests

    /// <summary>Every role against its own, its managed, another and an unknown team.</summary>
    /// <param name="role">The caller's role.</param>
    /// <param name="own">Allowed on its own team.</param>
    /// <param name="managed">Allowed on the managed team.</param>
    /// <param name="other">Allowed on another or an unknown team.</param>
    [Theory]
    [InlineData(Roles.Employee, true, false, false)]
    [InlineData(Roles.Manager, true, true, false)]
    [InlineData(Roles.Admin, true, true, true)]
    public void Each_role_reads_what_it_may(string role, bool own, bool managed, bool other)
    {
        var caller = new CallerContext(Guid.NewGuid().ToString(), role, Own.ToString(), role == Roles.Manager ? Managed.ToString() : null);

        Assert.Equal(own, TeamAccess.Allows(caller, Own));
        Assert.Equal(managed, TeamAccess.Allows(caller, Managed));
        Assert.Equal(other, TeamAccess.Allows(caller, Other));
        Assert.Equal(other, TeamAccess.Allows(caller, Guid.NewGuid()));
    }

    /// <summary>A manager with no managed team reads only their own team.</summary>
    [Fact]
    public void A_manager_without_a_managed_team_reads_their_own()
    {
        var caller = new CallerContext(Guid.NewGuid().ToString(), Roles.Manager, Own.ToString(), null);

        Assert.True(TeamAccess.Allows(caller, Own));
        Assert.False(TeamAccess.Allows(caller, Managed));
    }

    /// <summary>A missing or malformed team claim names no team; an unknown role reads nothing.</summary>
    [Fact]
    public void Missing_claims_and_unknown_roles_read_nothing()
    {
        Assert.False(TeamAccess.Allows(new CallerContext(Guid.NewGuid().ToString(), Roles.Employee, string.Empty, null), Own));
        Assert.False(TeamAccess.Allows(new CallerContext(Guid.NewGuid().ToString(), Roles.Employee, "team-1", null), Own));
        Assert.False(TeamAccess.Allows(new CallerContext(Guid.NewGuid().ToString(), "auditor", Own.ToString(), null), Own));
    }

    /// <summary>Team IDs compare as UUIDs, whatever their letter case.</summary>
    [Fact]
    public void Team_ids_compare_as_uuids()
    {
        var caller = new CallerContext(Guid.NewGuid().ToString(), Roles.Employee, Own.ToString().ToUpperInvariant(), null);

        Assert.True(TeamAccess.Allows(caller, Own));
    }

    #endregion
}
