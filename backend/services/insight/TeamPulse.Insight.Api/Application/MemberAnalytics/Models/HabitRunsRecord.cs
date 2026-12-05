namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>
/// One stored habit of the caller (data-model.md section 1 <c>HabitRuns</c>): what the streak trend is
/// read from (research R5). The habit's ID never leaves the store adapter.
/// </summary>
/// <param name="ActivityType">The habit's type, or null while only a <c>StreakUpdated</c> has arrived.</param>
/// <param name="Runs">The habit's runs, sorted.</param>
/// <param name="LongestStreak">The newest <c>StreakUpdated</c>'s longest streak, or null.</param>
public sealed record HabitRunsRecord(string? ActivityType, IReadOnlyList<HabitRun> Runs, int? LongestStreak);
