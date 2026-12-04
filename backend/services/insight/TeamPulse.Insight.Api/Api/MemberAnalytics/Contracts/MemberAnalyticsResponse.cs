using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Api.MemberAnalytics.Contracts;

/// <summary>The caller's own analytics (<c>MemberAnalytics</c> in insight.yaml, <c>getMyAnalytics</c>).</summary>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
/// <param name="ActivityType">The filter, or null for all types.</param>
/// <param name="Total">The figure over the selected types and the range.</param>
/// <param name="Days">One figure per date.</param>
/// <param name="ActivityTypes">Every type in canonical order, or only the filtered one.</param>
public sealed record MemberAnalyticsResponse(
    DateOnly From,
    DateOnly To,
    string? ActivityType,
    MemberFigureResponse Total,
    IReadOnlyList<MemberDayFigureResponse> Days,
    IReadOnlyList<MemberActivityTypeResponse> ActivityTypes)
{
    #region Public methods

    /// <summary>Maps the use case's analytics.</summary>
    /// <param name="model">The analytics.</param>
    /// <returns>The response.</returns>
    public static MemberAnalyticsResponse FromModel(MemberAnalyticsModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new MemberAnalyticsResponse(
            model.From,
            model.To,
            model.ActivityType,
            MemberFigureResponse.From(model.Total),
            model.Days.Select(MemberDayFigureResponse.From).ToList(),
            model.ActivityTypes.Select(MemberActivityTypeResponse.From).ToList());
    }

    #endregion
}
