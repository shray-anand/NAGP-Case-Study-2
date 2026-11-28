using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Application;

namespace TeamPulse.Tracking.Api;

/// <summary>
/// Every Event Tracking operation, under <c>/api/tracking</c> (contracts/openapi/tracking.yaml,
/// research R11). Both need a signed-in caller of any role, and neither takes a user identifier:
/// entries are always the caller's own (FR-020). Dates and query values bind as strings, so the
/// handlers validate them.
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
        var api = app.MapTeamPulseApi()
            .WithTags("Entries")
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        api.MapPut("/habits/{habitId:guid}/entries/{activityDate}", LogAsync).WithName("logActivity")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        api.MapGet("/entries", ListAsync).WithName("listEntries");
        return app;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// <c>PUT /api/tracking/habits/{habitId}/entries/{activityDate}</c>: <c>201</c> when the entry was
    /// created, <c>200</c> when it changed or already had the status.
    /// </summary>
    private static async Task<Results<Created<ActivityEntryView>, Ok<ActivityEntryView>, ValidationProblem, ProblemHttpResult>> LogAsync(
        Guid habitId, string activityDate, LogActivityRequest? request, CallerContext caller, LogActivityHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(habitId, activityDate, request?.Status, caller, cancellationToken);
        return result.Failure switch
        {
            null when result.Value!.Created => TypedResults.Created((string?)null, result.Value.Entry),
            null => TypedResults.Ok(result.Value!.Entry),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    /// <summary><c>GET /api/tracking/entries</c>: one page of the caller's own entries.</summary>
    private static async Task<Results<Ok<PagedResponse<ActivityEntryView>>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? habitId,
        string? activityType,
        string? status,
        string? from,
        string? to,
        string? page,
        string? pageSize,
        CallerContext caller,
        ListEntriesHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(habitId, activityType, status, from, to, page, pageSize, caller, cancellationToken);
        return result.Failure switch
        {
            null => TypedResults.Ok(result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    #endregion
}
