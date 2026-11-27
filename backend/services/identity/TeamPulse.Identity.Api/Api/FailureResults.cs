using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Api;

/// <summary>Maps use-case failures to RFC 9457 responses.</summary>
public static class FailureResults
{
    #region Public methods

    /// <summary>The <c>400</c> response for a validation failure, with <c>errors</c> keyed by field (FR-036).</summary>
    /// <param name="failure">A <see cref="FailureKind.Validation"/> failure.</param>
    /// <returns>The response.</returns>
    public static ValidationProblem ToValidationProblem(this Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return TypedResults.ValidationProblem(failure.Errors ?? new Dictionary<string, string[]>());
    }

    /// <summary>The problem response for any other failure: 401, 404 or 409, with its detail.</summary>
    /// <param name="failure">A failure other than validation.</param>
    /// <returns>The response.</returns>
    public static ProblemHttpResult ToProblem(this Failure failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        var status = failure.Kind switch
        {
            FailureKind.Unauthorized => StatusCodes.Status401Unauthorized,
            FailureKind.NotFound => StatusCodes.Status404NotFound,
            FailureKind.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest,
        };
        return TypedResults.Problem(statusCode: status, detail: failure.Detail);
    }

    #endregion
}
