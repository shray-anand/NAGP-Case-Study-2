using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Data;

namespace TeamPulse.Identity.Accounts;

/// <summary>
/// <c>GET /api/identity/me</c>: the caller's own account, read from the current stored state
/// (FR-026). It takes no user ID, so nobody can read another person's account here (FR-027).
/// </summary>
public static class MeEndpoint
{
    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapGet("/me", HandleAsync)
            .WithName("getMe")
            .WithTags("Account")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<Results<Ok<Account>, ProblemHttpResult>> HandleAsync(
        CallerContext caller, IdentityDbContext db, CancellationToken cancellationToken)
    {
        var account = Guid.TryParse(caller.UserId, out var id) ? await LoadAsync(db, id, cancellationToken) : null;

        // A valid session for an account that no longer exists, for example after a reset.
        return account is null
            ? TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized)
            : TypedResults.Ok(account);
    }

    public static Task<Account?> LoadAsync(IdentityDbContext db, Guid id, CancellationToken cancellationToken) =>
        db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new Account(
                u.Id,
                u.Email,
                u.DisplayName,
                u.Role,
                new TeamRef(u.Team!.Id, u.Team.Name),
                u.ManagedTeam == null ? null : new TeamRef(u.ManagedTeam.Id, u.ManagedTeam.Name)))
            .FirstOrDefaultAsync(cancellationToken);
}
