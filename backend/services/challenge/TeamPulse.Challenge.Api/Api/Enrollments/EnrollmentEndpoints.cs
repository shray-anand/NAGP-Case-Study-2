using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Challenges.Api.Enrollments.Contracts;
using TeamPulse.Challenges.Application.Enrollments.Commands;
using TeamPulse.Challenges.Application.Enrollments.Queries;

namespace TeamPulse.Challenges.Api.Enrollments;

/// <summary>
/// The caller's own participation (US2, US3; contracts/openapi/challenge.yaml): joining, and reading
/// their own progress. Joining is a <c>PUT</c>, because joining twice is the same as once: <c>201</c> for
/// a new enrollment, <c>200</c> for an existing one. Progress has no <c>404</c>: anything that isn't the
/// caller's reads as zeros (FR-020).
/// </summary>
public static class EnrollmentEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="challenges">The <c>/api/challenges</c> route group.</param>
    public static void Map(RouteGroupBuilder challenges)
    {
        ArgumentNullException.ThrowIfNull(challenges);
        challenges.MapPut("/{challengeId:guid}/enrollment", JoinAsync).WithName("joinChallenge").WithTags("Enrollment")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        challenges.MapGet("/{challengeId:guid}/progress", GetProgressAsync).WithName("getMyProgress").WithTags("Enrollment")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    #endregion

    #region Private methods

    /// <summary><c>GET /api/challenges/{challengeId}/progress</c>: the caller's own progress, or zeros.</summary>
    private static async Task<Results<Ok<ProgressResponse>, ProblemHttpResult>> GetProgressAsync(
        Guid challengeId, CallerContext caller, GetMyProgressHandler handler, CancellationToken cancellationToken)
    {
        // No field to validate, so no 400: the contract declares 200, 401 and 503 only.
        var result = await handler.HandleAsync(new GetMyProgressQuery(challengeId), caller, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(ProgressResponse.From(result.Value!)) : result.Failure.ToProblem();
    }

    /// <summary><c>PUT /api/challenges/{challengeId}/enrollment?today=</c>: joins the challenge.</summary>
    private static async Task<Results<Created<EnrollmentResponse>, Ok<EnrollmentResponse>, ValidationProblem, ProblemHttpResult>> JoinAsync(
        Guid challengeId, string? today, CallerContext caller, JoinChallengeHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(new JoinChallengeCommand(challengeId, today), caller, cancellationToken);
        return result.Failure switch
        {
            null when result.Value!.Created => TypedResults.Created(
                $"/api/challenges/{challengeId:D}/enrollment", EnrollmentResponse.From(result.Value.Enrollment)),
            null => TypedResults.Ok(EnrollmentResponse.From(result.Value!.Enrollment)),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    #endregion
}
