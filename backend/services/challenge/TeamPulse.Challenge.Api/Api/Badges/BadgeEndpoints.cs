using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Api.Badges.Contracts;
using TeamPulse.Challenges.Application.Badges.Queries;

namespace TeamPulse.Challenges.Api.Badges;

/// <summary>
/// The caller's badge collection (US4, FR-024; contracts/openapi/challenge.yaml). A literal segment, so it
/// is mapped beside the <c>{challengeId:guid}</c> routes without clashing with them.
/// </summary>
public static class BadgeEndpoints
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="challenges">The <c>/api/challenges</c> route group.</param>
    public static void Map(RouteGroupBuilder challenges)
    {
        ArgumentNullException.ThrowIfNull(challenges);
        challenges.MapGet("/badges", GetAsync).WithName("getMyBadges").WithTags("Badges")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/challenges/badges</c>: every badge with the caller's earned dates.</summary>
    private static async Task<Results<Ok<BadgeCollectionResponse>, ProblemHttpResult>> GetAsync(
        CallerContext caller, GetMyBadgesHandler handler, CancellationToken cancellationToken)
    {
        // No field to validate, so no 400: the contract declares 200, 401 and 503 only.
        var result = await handler.HandleAsync(new GetMyBadgesQuery(), caller, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(BadgeCollectionResponse.From(result.Value!)) : result.Failure.ToProblem();
    }

    #endregion
}
