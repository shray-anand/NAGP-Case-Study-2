using System.Diagnostics.CodeAnalysis;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Habits.Application.Habits.Models;

/// <summary>
/// The caller as the Habit service sees them: the token's <c>sub</c> and <c>team_id</c> as UUIDs
/// (data-model.md section 1 "Access"). The role and the managed team are deliberately absent, so no
/// handler can grant access by role (FR-012).
/// </summary>
/// <param name="UserId">The token's <c>sub</c>.</param>
/// <param name="TeamId">The token's <c>team_id</c>.</param>
public sealed record HabitCaller(Guid UserId, Guid TeamId)
{
    #region Public methods

    /// <summary>
    /// Reads the caller from a validated token. Identity issues UUIDs for both claims; anything else
    /// isn't a caller this service can own habits for.
    /// </summary>
    /// <param name="caller">The validated caller.</param>
    /// <param name="habitCaller">The caller, when both claims are UUIDs.</param>
    /// <returns>True when both claims are UUIDs.</returns>
    public static bool TryFrom(CallerContext caller, [NotNullWhen(true)] out HabitCaller? habitCaller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        habitCaller = Guid.TryParse(caller.UserId, out var userId) && Guid.TryParse(caller.TeamId, out var teamId)
            ? new HabitCaller(userId, teamId)
            : null;
        return habitCaller is not null;
    }

    #endregion
}
