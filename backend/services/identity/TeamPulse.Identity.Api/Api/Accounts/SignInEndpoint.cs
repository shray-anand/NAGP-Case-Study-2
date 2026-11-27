using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Http;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Api.Accounts;

/// <summary><c>POST /api/identity/sessions</c>: sign-in (FR-008 to FR-015).</summary>
public static class SignInEndpoint
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="api">The Identity route group.</param>
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost("/sessions", HandleAsync)
            .AllowAnonymous()
            .WithName("signIn")
            .WithTags("Sessions")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    #endregion

    #region Private methods

    /// <summary>Resolves the client address behind the trusted proxies and runs the sign-in.</summary>
    private static async Task<Results<Ok<SessionResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        SignInRequest? request,
        HttpContext http,
        SignInHandler handler,
        IOptions<SignInOptions> options,
        CancellationToken cancellationToken)
    {
        var client = ClientAddress.Resolve(
            http.Connection.RemoteIpAddress?.ToString(),
            http.Request.Headers[ClientAddress.ForwardedForHeader].ToString(),
            options.Value.TrustedProxyHops);
        var result = await handler.HandleAsync(new SignInCommand(request?.Email, request?.Password, client), cancellationToken);
        return result.Failure switch
        {
            null => TypedResults.Ok(result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    #endregion
}
