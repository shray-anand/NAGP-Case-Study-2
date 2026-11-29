using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Teams;

namespace TeamPulse.Identity.Api.Teams;

/// <summary><c>GET /api/identity/teams</c>: team identifiers and names, without signing in (FR-017).</summary>
public static class TeamListEndpoint
{
    #region Public methods

    /// <summary>Maps the operation.</summary>
    /// <param name="api">The Identity route group.</param>
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/teams", ListAsync).AllowAnonymous().WithName("listTeams").WithTags("Teams");
    }

    #endregion

    #region Private methods

    /// <summary>Lists one page of teams.</summary>
    private static async Task<Results<Ok<PagedResponse<TeamRef>>, ValidationProblem>> ListAsync(
        string? page, string? pageSize, ListTeamsHandler handler, CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(page, pageSize, cancellationToken);
        return result.IsSuccess ? TypedResults.Ok(result.Value!) : result.Failure.ToValidationProblem();
    }

    #endregion
}
