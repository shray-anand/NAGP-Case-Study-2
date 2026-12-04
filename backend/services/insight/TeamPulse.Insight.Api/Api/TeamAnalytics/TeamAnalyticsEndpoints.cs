using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Insight.Api.TeamAnalytics.Contracts;
using TeamPulse.Insight.Application.TeamAnalytics.Queries;

namespace TeamPulse.Insight.Api.TeamAnalytics;

/// <summary>
/// A team's aggregates (US2, US4; contracts/openapi/insight.yaml <c>getTeamAnalytics</c>). The route
/// constraint is data-model.md section 10 <c>FieldRule.teamId</c>: anything but a UUID answers <c>404</c>.
/// Refused teams answer one identical <c>403</c>, whether or not they exist.
/// </summary>
public static class TeamAnalyticsEndpoints
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="insights">The <c>/api/insights</c> route group.</param>
    public static void Map(RouteGroupBuilder insights)
    {
        ArgumentNullException.ThrowIfNull(insights);
        insights.MapGet("/teams/{teamId:guid}", GetTeamAsync).WithName("getTeamAnalytics").WithTags("Team analytics")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/insights/teams/{teamId}?today=&amp;from=&amp;to=&amp;activityType=</c>: a team's aggregates.</summary>
    private static async Task<Results<Ok<TeamAnalyticsResponse>, ValidationProblem, ProblemHttpResult>> GetTeamAsync(
        Guid teamId,
        string? today,
        string? from,
        string? to,
        string? activityType,
        CallerContext caller,
        GetTeamAnalyticsHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetTeamAnalyticsQuery(teamId, today, from, to, activityType), caller, cancellationToken);
        return ApiResults.From(result, model => TypedResults.Ok(TeamAnalyticsResponse.FromModel(model)));
    }

    #endregion
}
