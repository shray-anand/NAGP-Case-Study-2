using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.Identity.Accounts;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Admin;

/// <summary><c>AdminUser</c> in the contract.</summary>
public sealed record AdminUser(
    Guid Id, string Email, string DisplayName, string Role, TeamRef Team, TeamRef? ManagedTeam, string Status, DateTimeOffset CreatedAt);

/// <summary><c>SetRoleRequest</c>. <c>managedTeamId</c> is required for managers and ignored otherwise.</summary>
public sealed record SetRoleRequest(string? Role, string? ManagedTeamId);

/// <summary><c>SetStatusRequest</c>.</summary>
public sealed record SetStatusRequest(string? Status);

/// <summary>
/// Users for administrators (US4, FR-019 to FR-024). Role and status changes take effect at the
/// user's next sign-in: sessions issued earlier keep their claims until they expire.
/// </summary>
public static class UserAdminEndpoints
{
    // pg_advisory_xact_lock key for role and status changes: "tp-admin" as a 64-bit integer. It
    // serialises every change that could affect the number of active administrators (research R8).
    private const long AdminChangeLock = 0x74702D61646D696E;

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

    private static async Task<Results<Ok<PagedResponse<AdminUser>>, ValidationProblem>> ListAsync(
        string? teamId,
        string? role,
        string? status,
        string? page,
        string? pageSize,
        IdentityDbContext db,
        CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var team = FieldRules.TeamIdFilter(teamId, errors);
        var roleFilter = FieldRules.RoleFilter(role, errors);
        var statusFilter = FieldRules.StatusFilter(status, errors);
        var pageNumber = FieldRules.Page(page, errors);
        var size = FieldRules.PageSize(pageSize, errors);
        if (errors.HasErrors)
        {
            return errors.ToProblem();
        }

        var users = db.Users.AsNoTracking();
        if (team is { } t)
        {
            users = users.Where(u => u.TeamId == t);
        }

        if (roleFilter is not null)
        {
            users = users.Where(u => u.Role == roleFilter);
        }

        if (statusFilter is not null)
        {
            users = users.Where(u => u.Status == statusFilter);
        }

        var total = await users.CountAsync(cancellationToken);
        var items = await Project(users.OrderBy(u => u.DisplayName).ThenBy(u => u.Id)
                .Skip(Paging.Skip(pageNumber, size))
                .Take(size))
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(new PagedResponse<AdminUser>(items, pageNumber, size, total));
    }

    private static async Task<Results<Ok<AdminUser>, ValidationProblem, ProblemHttpResult>> SetRoleAsync(
        Guid userId,
        SetRoleRequest? request,
        CallerContext caller,
        IdentityDbContext db,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var role = FieldRules.Role(request?.Role, errors);
        var managedTeamId = FieldRules.ManagedTeamId(role, request?.ManagedTeamId, errors);
        if (managedTeamId is { } managed && !await db.Teams.AnyAsync(t => t.Id == managed, cancellationToken))
        {
            errors.Add("managedTeamId", FieldRules.ManagedTeamIdMessage);
        }

        if (errors.HasErrors || role is null)
        {
            return errors.ToProblem();
        }

        return await ChangeAsync(
            userId,
            db,
            time,
            (target, otherAdmins) => AdminChangeRules.DecideRole(target, role, managedTeamId, otherAdmins),
            user => IdentityLog.RoleChanged(loggers.CreateLogger(IdentityLog.Category), user.Id, caller.UserId, user.Role),
            cancellationToken);
    }

    private static async Task<Results<Ok<AdminUser>, ValidationProblem, ProblemHttpResult>> SetStatusAsync(
        Guid userId,
        SetStatusRequest? request,
        CallerContext caller,
        IdentityDbContext db,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var status = FieldRules.Status(request?.Status, errors);
        if (errors.HasErrors || status is null)
        {
            return errors.ToProblem();
        }

        return await ChangeAsync(
            userId,
            db,
            time,
            (target, otherAdmins) => AdminChangeRules.DecideStatus(target, status, otherAdmins),
            user => IdentityLog.StatusChanged(loggers.CreateLogger(IdentityLog.Category), user.Id, caller.UserId, user.Status),
            cancellationToken);
    }

    /// <summary>
    /// Runs one role or status change in a transaction that first takes the advisory lock, then
    /// loads the target (404), applies the rule (409 for the last administrator) and saves. The
    /// audit event is logged only when something changed.
    /// </summary>
    private static async Task<Results<Ok<AdminUser>, ValidationProblem, ProblemHttpResult>> ChangeAsync(
        Guid userId,
        IdentityDbContext db,
        TimeProvider time,
        Func<AccountState, int, ChangeDecision> decide,
        Action<User> logChange,
        CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdminChangeLock})", cancellationToken);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound);
        }

        var otherActiveAdmins = await db.Users.CountAsync(
            u => u.Id != userId && u.Role == Roles.Admin && u.Status == FieldRules.Active, cancellationToken);
        var decision = decide(new AccountState(user.Role, user.ManagedTeamId, user.Status), otherActiveAdmins);

        switch (decision.Outcome)
        {
            case ChangeOutcome.LastAdministrator:
                return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: AdminChangeRules.LastAdministratorDetail);
            case ChangeOutcome.ManagedTeamRequired:
                var errors = new FieldErrors();
                errors.Add("managedTeamId", FieldRules.ManagedTeamIdMessage);
                return errors.ToProblem();
            case ChangeOutcome.Changed:
                user.Role = decision.After.Role;
                user.ManagedTeamId = decision.After.ManagedTeamId;
                user.Status = decision.After.Status;
                user.UpdatedAt = time.GetUtcNow();
                await db.SaveChangesAsync(cancellationToken);
                break;
            case ChangeOutcome.NoChange:
            default:
                break;
        }

        await transaction.CommitAsync(cancellationToken);
        if (decision.Outcome == ChangeOutcome.Changed)
        {
            logChange(user);
        }

        return TypedResults.Ok(await Project(db.Users.AsNoTracking().Where(u => u.Id == userId)).SingleAsync(cancellationToken));
    }

    private static IQueryable<AdminUser> Project(IQueryable<User> users) => users.Select(u => new AdminUser(
        u.Id,
        u.Email,
        u.DisplayName,
        u.Role,
        new TeamRef(u.Team!.Id, u.Team.Name),
        u.ManagedTeam == null ? null : new TeamRef(u.ManagedTeam.Id, u.ManagedTeam.Name),
        u.Status,
        u.CreatedAt));
}
