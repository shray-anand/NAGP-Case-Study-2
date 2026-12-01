using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Application.Streaks.Models;

/// <summary>
/// What a streak read returns: one habit's current and longest streak on the member's calendar day.
/// No owner and no habit name (FR-021, constitution Principle I).
/// </summary>
/// <param name="HabitId">The habit.</param>
/// <param name="CurrentStreak">The current streak, with the lapse rule applied.</param>
/// <param name="LongestStreak">The longest streak.</param>
public sealed record StreakModel(Guid HabitId, int CurrentStreak, int LongestStreak)
{
    #region Public methods

    /// <summary>The model for <paramref name="snapshot"/> read on the member's <paramref name="today"/>.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="snapshot">The stored values.</param>
    /// <param name="today">The member's calendar day.</param>
    /// <returns>The model.</returns>
    public static StreakModel From(Guid habitId, StreakSnapshot snapshot, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new StreakModel(habitId, snapshot.CurrentOn(today), snapshot.LongestStreak);
    }

    #endregion
}
