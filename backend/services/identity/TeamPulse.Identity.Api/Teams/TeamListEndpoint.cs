using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Accounts;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Teams;

/// <summary>
/// <c>GET /api/identity/teams</c>: team identifiers and names, readable without signing in so the
/// registration page can offer them (FR-017). Nothing else about a team is returned here.
/// </summary>
public static class TeamListEndpoint
{
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/teams", ListAsync).AllowAnonymous().WithName("listTeams").WithTags("Teams");
    }

    private static async Task<Results<Ok<PagedResponse<TeamRef>>, ValidationProblem>> ListAsync(
        string? page, string? pageSize, IdentityDbContext db, CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var pageNumber = FieldRules.Page(page, errors);
        var size = FieldRules.PageSize(pageSize, errors);
        if (errors.HasErrors)
        {
            return errors.ToProblem();
        }

        var total = await db.Teams.CountAsync(cancellationToken);
        var items = await db.Teams.AsNoTracking()
            .OrderBy(t => EF.Functions.Collate(t.NormalizedName, "C"))
            .ThenBy(t => t.Id)
            .Skip(Paging.Skip(pageNumber, size))
            .Take(size)
            .Select(t => new TeamRef(t.Id, t.Name))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new PagedResponse<TeamRef>(items, pageNumber, size, total));
    }
}
