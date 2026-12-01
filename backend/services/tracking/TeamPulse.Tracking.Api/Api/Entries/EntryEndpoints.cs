using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Api.Entries.Contracts;
using TeamPulse.Tracking.Application.Entries.Commands;
using TeamPulse.Tracking.Application.Entries.Queries;

namespace TeamPulse.Tracking.Api.Entries;

/// <summary>
/// Logging a day and the history (US2, US4; contracts/openapi/tracking.yaml). Dates and query values
/// bind as strings, so the handlers validate them.
/// </summary>
public static class EntryEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="tracking">The <c>/api/tracking</c> route group.</param>
    public static void Map(RouteGroupBuilder tracking)
    {
        ArgumentNullException.ThrowIfNull(tracking);
        tracking.MapPut("/habits/{habitId:guid}/entries/{activityDate}", LogAsync).WithName("logActivity").WithTags("Entries")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        tracking.MapGet("/entries", ListAsync).WithName("listEntries").WithTags("Entries");
    }

    #endregion

    #region Private methods

    /// <summary>
    /// <c>PUT /api/tracking/habits/{habitId}/entries/{activityDate}</c>: <c>201</c> when the entry was
    /// created, <c>200</c> when it changed or already had the status.
    /// </summary>
    private static async Task<Results<Created<ActivityEntryResponse>, Ok<ActivityEntryResponse>, ValidationProblem, ProblemHttpResult>> LogAsync(
        Guid habitId, string activityDate, LogActivityRequest? request, CallerContext caller, LogActivityHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new LogActivityCommand(habitId, activityDate, request?.Status), caller, cancellationToken);
        return result.Failure switch
        {
            null when result.Value!.Created => TypedResults.Created((string?)null, ActivityEntryResponse.From(result.Value.Entry)),
            null => TypedResults.Ok(ActivityEntryResponse.From(result.Value!.Entry)),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    /// <summary><c>GET /api/tracking/entries</c>: one page of the caller's own entries.</summary>
    private static async Task<Results<Ok<PagedResponse<ActivityEntryResponse>>, ValidationProblem, ProblemHttpResult>> ListAsync(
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
        var query = new ListEntriesQuery(habitId, activityType, status, from, to, page, pageSize);
        var result = await handler.HandleAsync(query, caller, cancellationToken);
        return ApiResults.From(result, entries => TypedResults.Ok(entries.MapItems(ActivityEntryResponse.From)));
    }

    #endregion
}
