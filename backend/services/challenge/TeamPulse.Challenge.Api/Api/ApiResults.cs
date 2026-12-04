using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;

namespace TeamPulse.Challenges.Api;

/// <summary>Maps a use case's result to HTTP: the success response, a validation problem, or a problem.</summary>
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

    /// <summary>Maps every item of a page.</summary>
    /// <typeparam name="TModel">The use case's item type.</typeparam>
    /// <typeparam name="TResponse">The response item type.</typeparam>
    /// <param name="page">The page.</param>
    /// <param name="map">Maps one item.</param>
    /// <returns>The page of responses.</returns>
    public static PagedResponse<TResponse> MapItems<TModel, TResponse>(this PagedResponse<TModel> page, Func<TModel, TResponse> map)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(map);
        return new PagedResponse<TResponse>(page.Items.Select(map).ToList(), page.Page, page.PageSize, page.Total);
    }

    #endregion
}
