using TeamPulse.BuildingBlocks;
using TeamPulse.Tracking.Api.Entries;
using TeamPulse.Tracking.Api.Streaks;

namespace TeamPulse.Tracking.Api;

/// <summary>
/// Every Event Tracking operation, under <c>/api/tracking</c> (contracts/openapi/tracking.yaml,
/// research R11; streak reads from specs/004-event-pipeline-streaks research R8). Every operation needs
/// a signed-in caller of any role, and none takes a user identifier: entries and streaks are always the
/// caller's own (FR-020, FR-021).
/// </summary>
public static class TrackingEndpoints
{
    #region Public methods

    /// <summary>Maps the Event Tracking API.</summary>
    /// <param name="app">The application.</param>
    /// <returns>The same application, for chaining.</returns>
    public static WebApplication MapTrackingApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var tracking = app.MapTeamPulseApi()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        EntryEndpoints.Map(tracking);
        StreakEndpoints.Map(tracking);
        return app;
    }

    #endregion
}
