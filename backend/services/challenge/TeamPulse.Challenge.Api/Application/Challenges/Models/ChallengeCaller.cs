using System.Diagnostics.CodeAnalysis;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Challenges.Application.Challenges.Models;

/// <summary>
/// The caller as the Challenge service sees them: the token's <c>sub</c> and <c>team_id</c> as UUIDs,
/// and whether they are an administrator (FR-001, FR-031). The managed team is deliberately absent:
/// managing a team grants nothing here, so a manager gets exactly what a member gets (FR-020).
/// </summary>
/// <param name="UserId">The token's <c>sub</c>.</param>
/// <param name="TeamId">The token's <c>team_id</c>.</param>
/// <param name="IsAdministrator">Whether the token's role is <c>admin</c>.</param>
public sealed record ChallengeCaller(Guid UserId, Guid TeamId, bool IsAdministrator)
{
    #region Constants and fields

    /// <summary>The <c>403</c> detail for creating or deleting without the admin role.</summary>
    public const string AdministratorsOnlyDetail = "Only administrators can do this.";

    #endregion

    #region Public methods

    /// <summary>
    /// Reads the caller from a validated token. Identity issues UUIDs for both claims; anything else
    /// isn't a caller this service can serve.
    /// </summary>
    /// <param name="caller">The validated caller.</param>
    /// <param name="challengeCaller">The caller, when both claims are UUIDs.</param>
    /// <returns>True when both claims are UUIDs.</returns>
    public static bool TryFrom(CallerContext caller, [NotNullWhen(true)] out ChallengeCaller? challengeCaller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        challengeCaller = Guid.TryParse(caller.UserId, out var userId) && Guid.TryParse(caller.TeamId, out var teamId)
            ? new ChallengeCaller(userId, teamId, string.Equals(caller.Role, Roles.Admin, StringComparison.Ordinal))
            : null;
        return challengeCaller is not null;
    }

    #endregion
}
