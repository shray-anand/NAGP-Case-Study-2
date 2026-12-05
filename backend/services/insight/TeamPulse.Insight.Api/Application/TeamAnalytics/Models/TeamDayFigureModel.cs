namespace TeamPulse.Insight.Application.TeamAnalytics.Models;

/// <summary>A team figure for one day (data-model.md section 9 <c>TeamAnalytics.days</c>).</summary>
/// <param name="Date">The day.</param>
/// <param name="Figure">The figure, shown or withheld.</param>
public sealed record TeamDayFigureModel(DateOnly Date, TeamFigureModel Figure);
