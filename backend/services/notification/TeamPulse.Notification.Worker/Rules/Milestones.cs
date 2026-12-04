namespace TeamPulse.Notification.Rules;

/// <summary>
/// The milestone rules (data-model.md section 6, research R8): the highest threshold reached, for a
/// habit's streak and for a team's progress in a challenge. A team below the minimum group size
/// reaches nothing, so no team figure ever goes to fewer than three people.
/// </summary>
public static class Milestones
{
    #region Constants and fields

    /// <summary>
    /// The fewest participants a team needs before any team figure is announced (constitution
    /// Principle I, system design section 13 Q7, FR-019).
    /// </summary>
    public const int MinimumGroupSize = 3;

    /// <summary>Streak milestones, in days of <c>currentStreak</c> (FR-014).</summary>
    public static readonly IReadOnlyList<int> StreakThresholds = [3, 7, 14, 30, 60, 100];

    /// <summary>Team milestones, in <c>percentComplete</c> (FR-018).</summary>
    public static readonly IReadOnlyList<int> TeamThresholds = [25, 50, 75, 100];

    #endregion

    #region Public methods

    /// <summary>The highest streak milestone at or below <paramref name="currentStreak"/>.</summary>
    /// <param name="currentStreak">The habit's current streak, in days.</param>
    /// <returns>The milestone, or null when the streak is below the first one.</returns>
    public static int? ForStreak(int currentStreak) => Highest(StreakThresholds, currentStreak);

    /// <summary>
    /// The highest team milestone at or below <paramref name="percentComplete"/>, for a team of at
    /// least <see cref="MinimumGroupSize"/> participants.
    /// </summary>
    /// <param name="percentComplete">The team's progress, in percent.</param>
    /// <param name="participants">The team's participants, as the Challenge service counts them.</param>
    /// <returns>The milestone, or null for a smaller team or progress below the first one.</returns>
    public static int? ForTeam(int percentComplete, int participants) =>
        participants < MinimumGroupSize ? null : Highest(TeamThresholds, percentComplete);

    #endregion

    #region Private methods

    /// <summary>The last threshold at or below the value, or null.</summary>
    private static int? Highest(IReadOnlyList<int> thresholds, int value)
    {
        int? reached = null;
        foreach (var threshold in thresholds)
        {
            if (threshold <= value)
            {
                reached = threshold;
            }
        }

        return reached;
    }

    #endregion
}
