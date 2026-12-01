using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Tracking.Api.Streaks.Contracts;
using TeamPulse.Tracking.Application.Streaks.Queries;

namespace TeamPulse.Tracking.Api.Streaks;

/// <summary>
/// Streak reads (US1, FR-019 to FR-022; contracts/openapi/tracking.yaml). Answered from Event
/// Tracking's own streak store, never from the Habit service. There is no <c>403</c> or <c>404</c>:
/// anything that isn't the caller's reads as "no streak yet" (FR-021). Query values bind as strings,
/// so the handlers validate them.
/// </summary>
public static class StreakEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="tracking">The <c>/api/tracking</c> route group.</param>
    public static void Map(RouteGroupBuilder tracking)
    {
        ArgumentNullException.ThrowIfNull(tracking);
        tracking.MapGet("/habits/{habitId:guid}/streak", GetAsync).WithName("getStreak").WithTags("Streaks")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        tracking.MapGet("/streaks", ListAsync).WithName("listStreaks").WithTags("Streaks")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/tracking/habits/{habitId}/streak?today=</c>: the caller's streak for one habit, or zeros.</summary>
    private static async Task<Results<Ok<StreakResponse>, ValidationProblem, ProblemHttpResult>> GetAsync(
        Guid habitId, string? today, CallerContext caller, GetStreakHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetStreakQuery(habitId, today), caller, cancellationToken);
        return ApiResults.From(result, streak => TypedResults.Ok(StreakResponse.From(streak)));
    }

    /// <summary><c>GET /api/tracking/streaks?today=</c>: one page of the caller's streaks.</summary>
    private static async Task<Results<Ok<PagedResponse<StreakResponse>>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? today, string? page, string? pageSize, CallerContext caller, ListStreaksHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new ListStreaksQuery(today, page, pageSize), caller, cancellationToken);
        return ApiResults.From(result, streaks => TypedResults.Ok(streaks.MapItems(StreakResponse.From)));
    }

    #endregion
}
