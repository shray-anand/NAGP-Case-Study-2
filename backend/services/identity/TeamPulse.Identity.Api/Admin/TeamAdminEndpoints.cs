using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Admin;

/// <summary><c>AdminTeam</c> in the contract. <c>memberCount</c> counts active accounts only.</summary>
public sealed record AdminTeam(Guid Id, string Name, int MemberCount, DateTimeOffset CreatedAt);

/// <summary><c>CreateTeamRequest</c>.</summary>
public sealed record CreateTeamRequest(string? Name);

/// <summary>Teams for administrators (US2, FR-016, FR-018).</summary>
public static class TeamAdminEndpoints
{
    public const string DuplicateName = "A team with this name already exists.";

    public static void Map(RouteGroupBuilder admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        admin.MapGet("/teams", ListAsync).WithName("adminListTeams");
        admin.MapPost("/teams", CreateAsync).WithName("adminCreateTeam").ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Ok<PagedResponse<AdminTeam>>, ValidationProblem>> ListAsync(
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
            .Select(t => new AdminTeam(
                t.Id,
                t.Name,
                db.Users.Count(u => u.TeamId == t.Id && u.Status == FieldRules.Active),
                t.CreatedAt))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new PagedResponse<AdminTeam>(items, pageNumber, size, total));
    }

    private static async Task<Results<Created<AdminTeam>, ValidationProblem, ProblemHttpResult>> CreateAsync(
        CreateTeamRequest? request,
        CallerContext caller,
        IdentityDbContext db,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var name = FieldRules.TeamName(request?.Name, errors);
        if (errors.HasErrors || name is null)
        {
            return errors.ToProblem();
        }

        var team = Team.Create(name, time.GetUtcNow());
        if (await db.Teams.AnyAsync(t => t.NormalizedName == team.NormalizedName, cancellationToken))
        {
            return Conflict();
        }

        db.Teams.Add(team);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation("ix_teams_normalized_name"))
        {
            // Another administrator created the same name at the same moment.
            return Conflict();
        }

        IdentityLog.TeamCreated(loggers.CreateLogger(IdentityLog.Category), team.Id, caller.UserId);
        return TypedResults.Created((string?)null, new AdminTeam(team.Id, team.Name, 0, team.CreatedAt));
    }

    private static ProblemHttpResult Conflict() =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: DuplicateName);
}
