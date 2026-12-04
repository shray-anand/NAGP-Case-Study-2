using System.Globalization;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// Builds members with tokens signed by <see cref="TestTokens"/>: a chosen <c>sub</c>, <c>team_id</c>,
/// role and <c>managed_team_id</c>. Every token is registered with the factory's sensitive-value scan.
/// </summary>
public static class TestMembers
{
    #region Public methods

    /// <summary>A member with a fresh ID.</summary>
    /// <param name="factory">The factory whose scan records the token.</param>
    /// <param name="teamId">The team; a fresh one when null.</param>
    /// <param name="role">The role: employee, manager or admin.</param>
    /// <param name="managedTeamId">A manager's managed team; the member's own team when null.</param>
    /// <returns>The member.</returns>
    public static TestMember Create(ChallengeFactory factory, Guid? teamId = null, string role = "employee", Guid? managedTeamId = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var userId = Guid.NewGuid();
        var team = teamId ?? Guid.NewGuid();
        Guid? managed = role == "manager" ? managedTeamId ?? team : null;
        var token = TestTokens.Instance.Create(role, claims =>
        {
            claims["sub"] = userId.ToString("D", CultureInfo.InvariantCulture);
            claims["team_id"] = team.ToString("D", CultureInfo.InvariantCulture);
            if (managed is { } id)
            {
                claims["managed_team_id"] = id.ToString("D", CultureInfo.InvariantCulture);
            }
        });
        factory.Scan.RegisterToken(token);
        return new TestMember(userId, team, role, managed, token);
    }

    /// <summary>A teammate of <paramref name="member"/>: same team, fresh ID.</summary>
    /// <param name="factory">The factory whose scan records the token.</param>
    /// <param name="member">The member whose team to join.</param>
    /// <param name="role">The teammate's role.</param>
    /// <returns>The teammate.</returns>
    public static TestMember TeammateOf(ChallengeFactory factory, TestMember member, string role = "employee")
    {
        ArgumentNullException.ThrowIfNull(member);
        return Create(factory, member.TeamId, role);
    }

    #endregion
}
