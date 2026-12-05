namespace TeamPulse.Insight.Application.MemberAnalytics.Queries;

/// <summary>Reads the caller's own analytics (<c>getMyAnalytics</c>). Values arrive raw and are validated by the handler.</summary>
/// <param name="Today">The raw <c>today</c>.</param>
/// <param name="From">The raw <c>from</c>.</param>
/// <param name="To">The raw <c>to</c>.</param>
/// <param name="ActivityType">The raw <c>activityType</c>, or null.</param>
public sealed record GetMyAnalyticsQuery(string? Today, string? From, string? To, string? ActivityType);
