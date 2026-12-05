using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Insight.Application.Privacy;

/// <summary>
/// Who may read a team's analytics (data-model.md section 8 <c>TeamAccess</c>, FR-009, FR-012, research
/// R8): an administrator any team, a manager their own and their managed team, an employee their own
/// team. The session's <c>team_id</c> and <c>managed_team_id</c> decide; nobody else may read, and the
/// answer is the same whether or not the team exists.
/// </summary>
public static class TeamAccess
{
    #region Constants and fields

    /// <summary>The <c>403</c> detail for every refused team, existing or not.</summary>
    public const string RefusedDetail = "You can't view this team's analytics.";

    #endregion

    #region Public methods

    /// <summary>Whether <paramref name="caller"/> may read <paramref name="teamId"/>'s analytics.</summary>
    /// <param name="caller">The validated caller.</param>
    /// <param name="teamId">The requested team.</param>
    /// <returns>True when allowed.</returns>
    public static bool Allows(CallerContext caller, Guid teamId)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return caller.Role switch
        {
            Roles.Admin => true,
            Roles.Manager => Is(caller.TeamId, teamId) || Is(caller.ManagedTeamId, teamId),
            Roles.Employee => Is(caller.TeamId, teamId),
            _ => false,
        };
    }

    #endregion

    #region Private methods

    /// <summary>Whether a claim names <paramref name="teamId"/>. A missing or malformed claim names no team.</summary>
    private static bool Is(string? claim, Guid teamId) => Guid.TryParse(claim, out var id) && id == teamId;

    #endregion
}
