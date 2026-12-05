using TeamPulse.BuildingBlocks;
using TeamPulse.Insight.Api.MemberAnalytics;
using TeamPulse.Insight.Api.TeamAnalytics;

namespace TeamPulse.Insight.Api;

/// <summary>
/// Every Insight operation, under <c>/api/insights</c> (contracts/openapi/insight.yaml, research R9). All
/// of them need a signed-in caller. None takes a user identifier, so no operation reads another member's
/// own analytics (FR-012). Each declares exactly the response codes of its contract operation.
/// </summary>
public static class InsightEndpoints
{
    #region Public methods

    /// <summary>Maps the Insight API.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication MapInsightApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var insights = app.MapTeamPulseApi()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        MemberAnalyticsEndpoints.Map(insights);
        TeamAnalyticsEndpoints.Map(insights);
        return app;
    }

    #endregion
}
