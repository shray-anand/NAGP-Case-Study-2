namespace TeamPulse.Insight.Application.TeamAnalytics.Models;

/// <summary>A team's aggregates (data-model.md section 9 <c>TeamAnalytics</c>, <c>getTeamAnalytics</c>). It carries no member's identity.</summary>
/// <param name="TeamId">The team.</param>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
/// <param name="ActivityType">The filter, or null for all types.</param>
/// <param name="MinimumGroupSize">The fewest contributors a figure needs to be shown.</param>
/// <param name="Total">Combined over every shown bucket of the selected types in the range.</param>
/// <param name="Days">One figure per date, combined over the selected types' shown buckets.</param>
/// <param name="ActivityTypes">Every type in canonical order, or only the filtered one.</param>
public sealed record TeamAnalyticsModel(
    Guid TeamId,
    DateOnly From,
    DateOnly To,
    string? ActivityType,
    int MinimumGroupSize,
    TeamFigureModel Total,
    IReadOnlyList<TeamDayFigureModel> Days,
    IReadOnlyList<TeamActivityTypeModel> ActivityTypes);
