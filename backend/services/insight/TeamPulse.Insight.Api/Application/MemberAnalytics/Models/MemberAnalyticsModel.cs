namespace TeamPulse.Insight.Application.MemberAnalytics.Models;

/// <summary>The caller's own analytics (data-model.md section 9 <c>MemberAnalytics</c>, <c>getMyAnalytics</c>).</summary>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
/// <param name="ActivityType">The filter, or null for all types.</param>
/// <param name="Total">The figure over the selected types and the range.</param>
/// <param name="Days">One figure per date, over the selected types.</param>
/// <param name="ActivityTypes">Every type in canonical order, or only the filtered one.</param>
public sealed record MemberAnalyticsModel(
    DateOnly From,
    DateOnly To,
    string? ActivityType,
    MemberFigureModel Total,
    IReadOnlyList<MemberDayFigureModel> Days,
    IReadOnlyList<MemberActivityTypeModel> ActivityTypes);
