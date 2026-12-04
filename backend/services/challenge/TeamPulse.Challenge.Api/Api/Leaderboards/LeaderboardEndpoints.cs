using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Api.Leaderboards.Contracts;
using TeamPulse.Challenges.Application.Leaderboards.Queries;

namespace TeamPulse.Challenges.Api.Leaderboards;

/// <summary>
/// A challenge's team standings (US3, FR-015 to FR-018; contracts/openapi/challenge.yaml), the same for
/// every reader. Answered from the progress store through the service's leaderboard policy.
/// </summary>
public static class LeaderboardEndpoints
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="challenges">The <c>/api/challenges</c> route group.</param>
    public static void Map(RouteGroupBuilder challenges)
    {
        ArgumentNullException.ThrowIfNull(challenges);
        challenges.MapGet("/{challengeId:guid}/leaderboard", GetAsync).WithName("getLeaderboard").WithTags("Leaderboards")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/challenges/{challengeId}/leaderboard?today=</c>: the team standings.</summary>
    private static async Task<Results<Ok<LeaderboardResponse>, ValidationProblem, ProblemHttpResult>> GetAsync(
        Guid challengeId, string? today, CallerContext caller, GetLeaderboardHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetLeaderboardQuery(challengeId, today), caller, cancellationToken);
        return ApiResults.From(result, leaderboard => TypedResults.Ok(LeaderboardResponse.From(leaderboard)));
    }

    #endregion
}
