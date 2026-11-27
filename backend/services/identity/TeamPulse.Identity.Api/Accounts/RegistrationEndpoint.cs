using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Security;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Accounts;

/// <summary>
/// <c>POST /api/identity/registrations</c> (US3, FR-001 to FR-007): a visitor registers as an
/// employee of an existing team and is signed in straight away. The role is always
/// <c>employee</c>, whatever the body says (FR-002).
/// </summary>
public static class RegistrationEndpoint
{
    public const string DuplicateEmail = "An account with this email address already exists.";

    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost("/registrations", HandleAsync)
            .AllowAnonymous()
            .WithName("register")
            .WithTags("Sessions")
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Results<Created<SessionResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        RegistrationRequest? request,
        IdentityDbContext db,
        PasswordHashing hashing,
        TokenIssuer issuer,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var errors = new FieldErrors();
        var email = FieldRules.Email(request?.Email, errors);
        var displayName = FieldRules.DisplayName(request?.DisplayName, errors);
        var password = FieldRules.RegistrationPassword(request?.Password, errors);
        var teamId = FieldRules.TeamId(request?.TeamId, errors);
        if (teamId is { } id && !await db.Teams.AnyAsync(t => t.Id == id, cancellationToken))
        {
            errors.Add("teamId", FieldRules.TeamIdMessage);
        }

        if (errors.HasErrors || email is null || displayName is null || password is null || teamId is null)
        {
            return errors.ToProblem();
        }

        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return Conflict();
        }

        var now = time.GetUtcNow();
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            DisplayName = displayName,
            PasswordHash = hashing.Hash(password),
            Role = Roles.Employee,
            TeamId = teamId.Value,
            ManagedTeamId = null,
            Status = FieldRules.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.IsUniqueViolation("ix_users_email"))
        {
            // The same address registered at the same moment.
            return Conflict();
        }

        IdentityLog.UserRegistered(loggers.CreateLogger(IdentityLog.Category), user.Id, user.TeamId);
        var session = issuer.Issue(user.Id, user.Role, user.TeamId, managedTeamId: null);
        return TypedResults.Created("/api/identity/me", session);
    }

    // Says only that the address is taken: nothing else about the existing account.
    private static ProblemHttpResult Conflict() =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: DuplicateEmail);
}
