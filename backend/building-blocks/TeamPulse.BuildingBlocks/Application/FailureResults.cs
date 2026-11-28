using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace TeamPulse.BuildingBlocks.Application;

/// <summary>
/// Maps use-case failures to RFC 9457 responses (specs/003-habits-activity-logging research R2). The
/// platform's problem details customisation adds <c>correlationId</c> and <c>traceId</c> to every
/// body.
/// </summary>
public static class FailureResults
{
    #region Public methods

    /// <summary>The HTTP status of each failure kind.</summary>
    /// <param name="kind">The failure kind.</param>
    /// <returns>400, 401, 403, 404, 409 or 503.</returns>
    public static int StatusCode(FailureKind kind) => kind switch
    {
        FailureKind.Validation => StatusCodes.Status400BadRequest,
        FailureKind.Unauthorized => StatusCodes.Status401Unauthorized,
        FailureKind.Forbidden => StatusCodes.Status403Forbidden,
        FailureKind.NotFound => StatusCodes.Status404NotFound,
        FailureKind.Conflict => StatusCodes.Status409Conflict,
        FailureKind.Unavailable => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status400BadRequest,
    };

    /// <summary>The <c>400</c> response for a validation failure, with <c>errors</c> keyed by field (FR-036).</summary>
    /// <param name="failure">A <see cref="FailureKind.Validation"/> failure.</param>
    /// <returns>The response.</returns>
    public static ValidationProblem ToValidationProblem(this Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return TypedResults.ValidationProblem(failure.Errors ?? new Dictionary<string, string[]>());
    }

    /// <summary>The problem response for any other failure: 401, 403, 404, 409 or 503, with its detail.</summary>
    /// <param name="failure">A failure other than validation.</param>
    /// <returns>The response.</returns>
    public static ProblemHttpResult ToProblem(this Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return TypedResults.Problem(statusCode: StatusCode(failure.Kind), detail: failure.Detail);
    }

    /// <summary>The response for any failure: a validation problem for field errors, otherwise a problem.</summary>
    /// <param name="failure">The failure.</param>
    /// <returns>The response.</returns>
    public static IResult ToHttpResult(this Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure.Kind == FailureKind.Validation ? failure.ToValidationProblem() : failure.ToProblem();
    }

    #endregion
}
