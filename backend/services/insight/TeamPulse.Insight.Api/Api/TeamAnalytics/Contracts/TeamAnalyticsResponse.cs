using TeamPulse.Insight.Application.TeamAnalytics.Models;

namespace TeamPulse.Insight.Api.TeamAnalytics.Contracts;

/// <summary>A team's aggregates (<c>TeamAnalytics</c> in insight.yaml, <c>getTeamAnalytics</c>). No member's identity.</summary>
/// <param name="TeamId">The team.</param>
/// <param name="From">The first day.</param>
/// <param name="To">The last day.</param>
/// <param name="ActivityType">The filter, or null for all types.</param>
/// <param name="MinimumGroupSize">The fewest contributors a figure needs to be shown.</param>
/// <param name="Total">Combined over every shown bucket of the selected types in the range.</param>
/// <param name="Days">One figure per date.</param>
/// <param name="ActivityTypes">Every type in canonical order, or only the filtered one.</param>
public sealed record TeamAnalyticsResponse(
    Guid TeamId,
    DateOnly From,
    DateOnly To,
    string? ActivityType,
    int MinimumGroupSize,
    TeamFigureResponse Total,
    IReadOnlyList<TeamDayFigureResponse> Days,
    IReadOnlyList<TeamActivityTypeResponse> ActivityTypes)
{
    #region Public methods

    /// <summary>Maps the policy's analytics.</summary>
    /// <param name="model">The analytics.</param>
    /// <returns>The response.</returns>
    public static TeamAnalyticsResponse FromModel(TeamAnalyticsModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new TeamAnalyticsResponse(
            model.TeamId,
            model.From,
            model.To,
            model.ActivityType,
            model.MinimumGroupSize,
            TeamFigureResponse.From(model.Total),
            model.Days.Select(TeamDayFigureResponse.From).ToList(),
            model.ActivityTypes.Select(TeamActivityTypeResponse.From).ToList());
    }

    #endregion
}
