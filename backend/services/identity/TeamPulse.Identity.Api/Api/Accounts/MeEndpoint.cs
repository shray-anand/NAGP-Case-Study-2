using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Application.Accounts;

namespace TeamPulse.Identity.Api.Accounts;

/// <summary><c>GET /api/identity/me</c>: the caller's own account (FR-026, FR-027).</summary>
public static class MeEndpoint
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="api">The Identity route group.</param>
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/me", HandleAsync)
            .WithName("getMe")
            .WithTags("Account")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    #endregion

    #region Private methods

    /// <summary>Reads the caller's account; 401 when it no longer exists.</summary>
    private static async Task<Results<Ok<Account>, ProblemHttpResult>> HandleAsync(
        CallerContext caller, GetOwnAccountHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(caller, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Failure.ToProblem();
    }

    #endregion
}
