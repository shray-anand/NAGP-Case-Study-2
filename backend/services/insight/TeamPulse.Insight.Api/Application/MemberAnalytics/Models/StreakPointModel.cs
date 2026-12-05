namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>One day of a type's streak trend (data-model.md section 6 <c>AnalyticsRules</c>).</summary>
/// <param name="Date">The day.</param>
/// <param name="Streak">The longest run ending on that day among the member's habits of the type; 0 when none.</param>
public sealed record StreakPointModel(DateOnly Date, int Streak);
