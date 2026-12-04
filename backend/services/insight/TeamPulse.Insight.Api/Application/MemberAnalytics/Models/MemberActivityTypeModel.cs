namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>A member's analytics for one activity type (data-model.md section 9 <c>MemberAnalytics.activityTypes</c>).</summary>
/// <param name="ActivityType">The type.</param>
/// <param name="Total">The type's figure over the range.</param>
/// <param name="Days">One figure per date of the range.</param>
/// <param name="StreakTrend">The type's streak trend.</param>
public sealed record MemberActivityTypeModel(string ActivityType, MemberFigureModel Total, IReadOnlyList<MemberDayFigureModel> Days, StreakTrendModel StreakTrend);
