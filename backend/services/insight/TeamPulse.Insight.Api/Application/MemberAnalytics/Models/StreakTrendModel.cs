namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>A type's streak trend over a range (data-model.md section 6 <c>AnalyticsRules</c>).</summary>
/// <param name="Points">One point per date of the range.</param>
/// <param name="LongestRunInRange">The highest trend value in the range.</param>
/// <param name="BestStreak">The habits' longest reported streak, and at least <paramref name="LongestRunInRange"/>.</param>
public sealed record StreakTrendModel(IReadOnlyList<StreakPointModel> Points, int LongestRunInRange, int BestStreak);
