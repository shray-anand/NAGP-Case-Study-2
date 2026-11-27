using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Teams;

namespace TeamPulse.Identity.Api.Admin;

/// <summary>Teams for administrators (US2, FR-016, FR-018).</summary>
public static class TeamAdminEndpoints
{
    #region Public methods

    /// <summary>Maps the operations.</summary>
    /// <param name="admin">The admin route group.</param>
    public static void Map(RouteGroupBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        admin.MapGet("/teams", ListAsync).WithName("adminListTeams");
        admin.MapPost("/teams", CreateAsync).WithName("adminCreateTeam").ProducesProblem(StatusCodes.Status409Conflict);
    }

    #endregion

    #region Private methods

    /// <summary>Lists one page of teams with their member counts.</summary>
    private static async Task<Results<Ok<PagedResponse<AdminTeam>>, ValidationProblem>> ListAsync(
        string? page, string? pageSize, ListAdminTeamsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(page, pageSize, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Failure.ToValidationProblem();
    }

    /// <summary>Creates a team.</summary>
    private static async Task<Results<Created<AdminTeam>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateTeamRequest? request, CallerContext caller, CreateTeamHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(request?.Name, caller, cancellationToken);
        return result.Failure switch
        {
            null => TypedResults.Created((string?)null, result.Value!),
            { Kind: FailureKind.Validation } failure => failure.ToValidationProblem(),
            var failure => failure.ToProblem(),
        };
    }

    #endregion
}
