using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Insight.Api.MemberAnalytics.Contracts;
using TeamPulse.Insight.Application.MemberAnalytics.Queries;

namespace TeamPulse.Insight.Api.MemberAnalytics;

/// <summary>
/// The caller's own analytics (US1; contracts/openapi/insight.yaml <c>getMyAnalytics</c>). The operation
/// takes no user identifier: it always reads the caller's own items (FR-012).
/// </summary>
public static class MemberAnalyticsEndpoints
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="insights">The <c>/api/insights</c> route group.</param>
    public static void Map(RouteGroupBuilder insights)
    {
        ArgumentNullException.ThrowIfNull(insights);
        insights.MapGet("/me", GetMineAsync).WithName("getMyAnalytics").WithTags("Analytics")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/insights/me?today=&amp;from=&amp;to=&amp;activityType=</c>: the caller's own analytics.</summary>
    private static async Task<Results<Ok<MemberAnalyticsResponse>, ValidationProblem, ProblemHttpResult>> GetMineAsync(
        string? today, string? from, string? to, string? activityType, CallerContext caller, GetMyAnalyticsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetMyAnalyticsQuery(today, from, to, activityType), caller, cancellationToken);
        return ApiResults.From(result, model => TypedResults.Ok(MemberAnalyticsResponse.FromModel(model)));
    }

    #endregion
}
