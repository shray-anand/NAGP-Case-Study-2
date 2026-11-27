using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Users;

namespace TeamPulse.Identity.Api.Admin;

/// <summary>
/// Users for administrators (US4, FR-019 to FR-024). Role and status changes take effect at the
/// user's next sign-in.
/// </summary>
public static class UserAdminEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="admin">The admin route group.</param>
    public static void Map(RouteGroupBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        admin.MapGet("/users", ListAsync).WithName("adminListUsers");
        admin.MapPut("/users/{userId:guid}/role", SetRoleAsync)
            .WithName("adminSetRole")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        admin.MapPut("/users/{userId:guid}/status", SetStatusAsync)
            .WithName("adminSetStatus")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    #endregion

    #region Private methods

    /// <summary>Lists one page of users.</summary>
    private static async Task<Results<Ok<PagedResponse<AdminUser>>, ValidationProblem>> ListAsync(
        string? teamId,
        string? role,
        string? status,
        string? page,
        string? pageSize,
        ListUsersHandler handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(teamId, role, status, page, pageSize, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Failure.ToValidationProblem();
    }

    /// <summary>Changes a user's role.</summary>
    private static async Task<Results<Ok<AdminUser>, ValidationProblem, ProblemHttpResult>> SetRoleAsync(
        Guid userId, SetRoleRequest? request, CallerContext caller, ChangeRoleHandler handler, CancellationToken cancellationToken) =>
        ToResponse(await handler.HandleAsync(userId, request?.Role, request?.ManagedTeamId, caller, cancellationToken));

    /// <summary>Changes a user's status.</summary>
    private static async Task<Results<Ok<AdminUser>, ValidationProblem, ProblemHttpResult>> SetStatusAsync(
        Guid userId, SetStatusRequest? request, CallerContext caller, ChangeStatusHandler handler, CancellationToken cancellationToken) =>
        ToResponse(await handler.HandleAsync(userId, request?.Status, caller, cancellationToken));

    /// <summary>The response for a role or status change.</summary>
    private static Results<Ok<AdminUser>, ValidationProblem, ProblemHttpResult> ToResponse(Result<AdminUser> result) =>
        result.Failure switch
        {
            null => TypedResults.Ok(result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };

    #endregion
}
