using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.Identity.Application.Accounts;
using TeamPulse.Identity.Application.Common;

namespace TeamPulse.Identity.Api.Accounts;

/// <summary>
/// <c>POST /api/identity/registrations</c> (US3, FR-001 to FR-007): a visitor registers as an
/// employee and is signed in straight away.
/// </summary>
public static class RegistrationEndpoint
{
    #region Constants and fields

    /// <summary>Where the new account can be read: the caller's own account.</summary>
    private const string AccountLocation = "/api/identity/me";

    #endregion

    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="api">The Identity route group.</param>
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost("/registrations", HandleAsync)
            .AllowAnonymous()
            .WithName("register")
            .WithTags("Sessions")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    #endregion

    #region Private methods

    /// <summary>Runs the registration.</summary>
    private static async Task<Results<Created<SessionResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        RegistrationRequest? request, RegisterUserHandler handler, CancellationToken cancellationToken)
    {
        var command = new RegistrationCommand(request?.Email, request?.DisplayName, request?.Password, request?.TeamId);
        var result = await handler.HandleAsync(command, cancellationToken);
        return result.Failure switch
        {
            null => TypedResults.Created(AccountLocation, result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    #endregion
}
