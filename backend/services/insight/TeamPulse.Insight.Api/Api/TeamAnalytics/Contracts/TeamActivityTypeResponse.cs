using TeamPulse.Insight.Application.TeamAnalytics.Models;

namespace TeamPulse.Insight.Api.TeamAnalytics.Contracts;

/// <summary>A team's figures for one activity type (<c>TeamActivityType</c> in insight.yaml).</summary>
/// <param name="ActivityType">The type.</param>
/// <param name="Total">Combined over the type's shown buckets in the range.</param>
/// <param name="Days">One bucket per date.</param>
public sealed record TeamActivityTypeResponse(string ActivityType, TeamFigureResponse Total, IReadOnlyList<TeamDayFigureResponse> Days)
{
    #region Public methods

    /// <summary>Maps the policy's type figures.</summary>
    /// <param name="type">The type figures.</param>
    /// <returns>The response.</returns>
    public static TeamActivityTypeResponse From(TeamActivityTypeModel type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new TeamActivityTypeResponse(type.ActivityType, TeamFigureResponse.From(type.Total), type.Days.Select(TeamDayFigureResponse.From).ToList());
    }

    #endregion
}
