using TeamPulse.BuildingBlocks;
using TeamPulse.Tracking.Api.Entries;

namespace TeamPulse.Tracking.Api;

/// <summary>
/// Every Event Tracking operation, under <c>/api/tracking</c> (contracts/openapi/tracking.yaml,
/// research R11). Both need a signed-in caller of any role, and neither takes a user identifier:
/// entries are always the caller's own (FR-020).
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
            .WithTags("Entries")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        EntryEndpoints.Map(tracking);
        return app;
    }

    #endregion
}
