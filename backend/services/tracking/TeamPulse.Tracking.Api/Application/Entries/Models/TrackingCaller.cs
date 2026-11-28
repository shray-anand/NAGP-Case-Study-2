using System.Diagnostics.CodeAnalysis;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Tracking.Application.Entries.Models;

/// <summary>
/// The caller as Event Tracking sees them: the token's <c>sub</c> and <c>team_id</c> as UUIDs. Entries
/// are always the caller's own; the role grants nothing (FR-020, constitution Principle I).
/// </summary>
/// <param name="UserId">The token's <c>sub</c>.</param>
/// <param name="TeamId">The token's <c>team_id</c>.</param>
public sealed record TrackingCaller(Guid UserId, Guid TeamId)
{
    #region Public methods

    /// <summary>Reads the caller from a validated token; both claims must be UUIDs.</summary>
    /// <param name="caller">The validated caller.</param>
    /// <param name="trackingCaller">The caller, when both claims are UUIDs.</param>
    /// <returns>True when both claims are UUIDs.</returns>
    public static bool TryFrom(CallerContext caller, [NotNullWhen(true)] out TrackingCaller? trackingCaller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        trackingCaller = Guid.TryParse(caller.UserId, out var userId) && Guid.TryParse(caller.TeamId, out var teamId)
            ? new TrackingCaller(userId, teamId)
            : null;
        return trackingCaller is not null;
    }

    #endregion
}
