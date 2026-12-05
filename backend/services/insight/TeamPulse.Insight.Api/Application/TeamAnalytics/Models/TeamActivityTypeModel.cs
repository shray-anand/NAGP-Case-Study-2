namespace TeamPulse.Insight.Application.TeamAnalytics.Models;

/// <summary>A team's figures for one activity type (data-model.md section 9 <c>TeamAnalytics.activityTypes</c>).</summary>
/// <param name="ActivityType">The type.</param>
/// <param name="Total">Combined over the type's shown buckets in the range.</param>
/// <param name="Days">One bucket per date of the range.</param>
public sealed record TeamActivityTypeModel(string ActivityType, TeamFigureModel Total, IReadOnlyList<TeamDayFigureModel> Days);
