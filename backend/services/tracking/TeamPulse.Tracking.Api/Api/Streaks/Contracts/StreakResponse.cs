using TeamPulse.Tracking.Application.Streaks.Models;

namespace TeamPulse.Tracking.Api.Streaks.Contracts;

/// <summary><c>Streak</c> in the contract (contracts/openapi/tracking.yaml): one habit's streak, in days, with no owner and no habit name.</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="CurrentStreak">The current streak on the member's day.</param>
/// <param name="LongestStreak">The longest streak.</param>
public sealed record StreakResponse(Guid HabitId, int CurrentStreak, int LongestStreak)
{
    #region Public methods

    /// <summary>The response for <paramref name="streak"/>.</summary>
    /// <param name="streak">The use case's model.</param>
    /// <returns>The response.</returns>
    public static StreakResponse From(StreakModel streak)
    {
        ArgumentNullException.ThrowIfNull(streak);
        return new StreakResponse(streak.HabitId, streak.CurrentStreak, streak.LongestStreak);
    }

    #endregion
}
