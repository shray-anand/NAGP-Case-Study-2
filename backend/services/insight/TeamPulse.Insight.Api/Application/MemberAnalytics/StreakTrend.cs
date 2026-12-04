using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Application.MemberAnalytics;

/// <summary>
/// The streak trend read-off of the analytics rules (data-model.md section 6 <c>AnalyticsRules</c>,
/// research R5): <c>streakOn(habit, d)</c> is <c>d − start + 1</c> for the run containing <c>d</c>, so a
/// run that starts before the range counts its earlier days; the trend of a type on a day is the highest
/// <c>streakOn</c> among the member's habits of that type; the best streak is the habits' longest reported
/// streak, and at least the longest run in the range. Habits without a type yet are left out.
/// </summary>
public static class StreakTrend
{
    #region Public methods

    /// <summary>The trend of <paramref name="activityType"/> over <paramref name="from"/> to <paramref name="to"/>.</summary>
    /// <param name="habits">The member's habits, of any type.</param>
    /// <param name="activityType">The type.</param>
    /// <param name="from">The first day.</param>
    /// <param name="to">The last day.</param>
    /// <returns>One point per date, the longest run in range and the best streak.</returns>
    public static StreakTrendModel For(IEnumerable<HabitRunsRecord> habits, string activityType, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(habits);
        var ofType = habits.Where(h => string.Equals(h.ActivityType, activityType, StringComparison.Ordinal)).ToList();
        var points = new List<StreakPointModel>();
        var longest = 0;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var streak = 0;
            foreach (var habit in ofType)
            {
                streak = Math.Max(streak, StreakOn(habit, day));
            }

            points.Add(new StreakPointModel(day, streak));
            longest = Math.Max(longest, streak);
        }

        var reported = ofType.Select(h => h.LongestStreak ?? 0).DefaultIfEmpty(0).Max();
        return new StreakTrendModel(points, longest, Math.Max(reported, longest));
    }

    #endregion

    #region Private methods

    /// <summary>The length of <paramref name="habit"/>'s run up to <paramref name="day"/>, or 0 when no run contains it.</summary>
    private static int StreakOn(HabitRunsRecord habit, DateOnly day)
    {
        foreach (var run in habit.Runs)
        {
            if (run.Start <= day && day <= run.End)
            {
                return day.DayNumber - run.Start.DayNumber + 1;
            }
        }

        return 0;
    }

    #endregion
}
