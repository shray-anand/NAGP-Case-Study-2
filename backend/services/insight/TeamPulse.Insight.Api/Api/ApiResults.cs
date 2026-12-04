using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;

namespace TeamPulse.Insight.Api;

/// <summary>
/// Maps a use case's result to HTTP: the success response, a <c>400</c> validation problem, or the
/// failure's problem (<c>403</c> <c>TeamNotAllowed</c>, <c>503</c> <c>AnalyticsUnavailable</c>). Problems
/// carry the safe detail only, never a stack trace.
/// </summary>
public static class ApiResults
{
    #region Public methods

    /// <summary>The success response, a <c>400</c> for field errors, or the failure's problem.</summary>
    /// <typeparam name="TValue">The use case's result.</typeparam>
    /// <typeparam name="TSuccess">The success response type.</typeparam>
    /// <param name="result">The use case's result.</param>
    /// <param name="success">Builds the success response.</param>
    /// <returns>The response.</returns>
    public static Results<TSuccess, ValidationProblem, ProblemHttpResult> From<TValue, TSuccess>(Result<TValue> result, Func<TValue, TSuccess> success)
        where TSuccess : IResult
    {
        ArgumentNullException.ThrowIfNull(success);
        return result.Failure switch
        {
            null => success(result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    #endregion
}
