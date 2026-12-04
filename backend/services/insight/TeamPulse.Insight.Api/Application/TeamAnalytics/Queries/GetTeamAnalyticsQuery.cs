namespace TeamPulse.Insight.Application.TeamAnalytics.Queries;

/// <summary>Reads a team's aggregates (<c>getTeamAnalytics</c>). Values arrive raw and are validated by the handler.</summary>
/// <param name="TeamId">The team, from the route.</param>
/// <param name="Today">The raw <c>today</c>.</param>
/// <param name="From">The raw <c>from</c>.</param>
/// <param name="To">The raw <c>to</c>.</param>
/// <param name="ActivityType">The raw <c>activityType</c>, or null.</param>
public sealed record GetTeamAnalyticsQuery(Guid TeamId, string? Today, string? From, string? To, string? ActivityType);
