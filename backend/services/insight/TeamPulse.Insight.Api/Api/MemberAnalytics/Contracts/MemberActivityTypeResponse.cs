using TeamPulse.Insight.Application.MemberAnalytics.Models;

namespace TeamPulse.Insight.Api.MemberAnalytics.Contracts;

/// <summary>A member's analytics for one activity type (<c>MemberActivityType</c> in insight.yaml).</summary>
/// <param name="ActivityType">The type.</param>
/// <param name="Total">The type's figure over the range.</param>
/// <param name="Days">One figure per date.</param>
/// <param name="StreakTrend">One trend point per date.</param>
/// <param name="LongestRunInRange">The highest trend value in the range.</param>
/// <param name="BestStreak">The best streak of the type's habits.</param>
public sealed record MemberActivityTypeResponse(
    string ActivityType,
    MemberFigureResponse Total,
    IReadOnlyList<MemberDayFigureResponse> Days,
    IReadOnlyList<StreakPointResponse> StreakTrend,
    int LongestRunInRange,
    int BestStreak)
{
    #region Public methods

    /// <summary>Maps the use case's type analytics.</summary>
    /// <param name="type">The type analytics.</param>
    /// <returns>The response.</returns>
    public static MemberActivityTypeResponse From(MemberActivityTypeModel type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new MemberActivityTypeResponse(
            type.ActivityType,
            MemberFigureResponse.From(type.Total),
            type.Days.Select(MemberDayFigureResponse.From).ToList(),
            type.StreakTrend.Points.Select(StreakPointResponse.From).ToList(),
            type.StreakTrend.LongestRunInRange,
            type.StreakTrend.BestStreak);
    }

    #endregion
}
