using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Challenges.Api.Challenges.Contracts;
using TeamPulse.Challenges.Application.Challenges.Commands;
using TeamPulse.Challenges.Application.Challenges.Queries;

namespace TeamPulse.Challenges.Api.Challenges;

/// <summary>
/// Challenges themselves (US1, US2; contracts/openapi/challenge.yaml): list, create, read and delete.
/// <c>{challengeId:guid}</c> keeps <c>/api/challenges/badges</c> from matching, and a non-UUID ID is a
/// <c>404</c>. Query values bind as strings, so the handlers validate them.
/// </summary>
public static class ChallengeManagementEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="challenges">The <c>/api/challenges</c> route group.</param>
    public static void Map(RouteGroupBuilder challenges)
    {
        ArgumentNullException.ThrowIfNull(challenges);
        challenges.MapGet(string.Empty, ListAsync).WithName("listChallenges").WithTags("Challenges");
        challenges.MapPost(string.Empty, CreateAsync).WithName("createChallenge").WithTags("Challenges")
            .ProducesProblem(StatusCodes.Status403Forbidden);
        challenges.MapGet("/{challengeId:guid}", GetAsync).WithName("getChallenge").WithTags("Challenges")
            .ProducesProblem(StatusCodes.Status404NotFound);
        challenges.MapDelete("/{challengeId:guid}", DeleteAsync).WithName("deleteChallenge").WithTags("Challenges")
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/challenges?today=</c>: one page of challenges.</summary>
    private static async Task<Results<Ok<PagedResponse<ChallengeResponse>>, ValidationProblem, ProblemHttpResult>> ListAsync(
        string? today,
        [FromQuery] string?[]? status,
        string? activityType,
        string? from,
        string? to,
        string? joined,
        string? page,
        string? pageSize,
        CallerContext caller,
        ListChallengesHandler handler,
        CancellationToken cancellationToken)
    {
        var query = new ListChallengesQuery(today, status, activityType, from, to, joined, page, pageSize);
        var result = await handler.HandleAsync(query, caller, cancellationToken);
        return ApiResults.From(result, challenges => TypedResults.Ok(challenges.MapItems(ChallengeResponse.From)));
    }

    /// <summary><c>POST /api/challenges?today=</c>: creates a challenge, <c>201</c> with its <c>Location</c>.</summary>
    private static async Task<Results<Created<ChallengeResponse>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        string? today, CreateChallengeRequest? request, CallerContext caller, CreateChallengeHandler handler, CancellationToken cancellationToken)
    {
        var command = new CreateChallengeCommand(
            today, request?.Name, request?.Description, request?.ActivityType, request?.StartDate, request?.EndDate, request?.Target);
        var result = await handler.HandleAsync(command, caller, cancellationToken);
        return ApiResults.From(result, challenge => TypedResults.Created($"/api/challenges/{challenge.Id:D}", ChallengeResponse.From(challenge)));
    }

    /// <summary><c>GET /api/challenges/{challengeId}?today=</c>: one challenge.</summary>
    private static async Task<Results<Ok<ChallengeResponse>, ValidationProblem, ProblemHttpResult>> GetAsync(
        Guid challengeId, string? today, CallerContext caller, GetChallengeHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new GetChallengeQuery(challengeId, today), caller, cancellationToken);
        return ApiResults.From(result, challenge => TypedResults.Ok(ChallengeResponse.From(challenge)));
    }

    /// <summary><c>DELETE /api/challenges/{challengeId}</c>: deletes a challenge nobody has joined.</summary>
    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid challengeId, CallerContext caller, DeleteChallengeHandler handler, CancellationToken cancellationToken)
    {
        // No field to validate, so no 400: the contract declares 204, 401, 403, 404 and 409 only.
        var result = await handler.HandleAsync(new DeleteChallengeCommand(challengeId), caller, cancellationToken);
        return result.IsSuccess ? TypedResults.NoContent() : result.Failure.ToProblem();
    }

    #endregion
}
