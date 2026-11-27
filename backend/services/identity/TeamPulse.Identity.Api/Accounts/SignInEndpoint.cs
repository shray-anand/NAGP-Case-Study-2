using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Data;
using TeamPulse.Identity.Security;
using TeamPulse.Identity.Validation;

namespace TeamPulse.Identity.Accounts;

/// <summary>
/// <c>POST /api/identity/sessions</c> (FR-008 to FR-015, research R6). Every failure gets the same
/// response and runs one password hash, so neither the body nor the timing says why it failed.
/// </summary>
public static class SignInEndpoint
{
    public const string GenericFailure =
        "The email address or password is incorrect, or sign-in is temporarily blocked. Try again later.";

    public static void Map(RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);
        api.MapPost("/sessions", HandleAsync)
            .AllowAnonymous()
            .WithName("signIn")
            .WithTags("Sessions")
            .ProducesProblem(StatusCodes.Status401Unauthorized);
    }

    private static async Task<Results<Ok<SessionResponse>, ValidationProblem, ProblemHttpResult>> HandleAsync(
        SignInRequest? request,
        HttpContext http,
        IdentityDbContext db,
        PasswordHashing hashing,
        TokenIssuer issuer,
        SignInThrottle throttle,
        IOptions<SignInOptions> options,
        TimeProvider time,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        // 1. A malformed request isn't a failed sign-in: no throttle row, no auth_failed.
        var errors = new FieldErrors();
        var email = FieldRules.Email(request?.Email, errors);
        var password = FieldRules.SignInPassword(request?.Password, errors);
        if (errors.HasErrors || email is null || password is null)
        {
            return errors.ToProblem();
        }

        // 2. The throttle key covers this email address from this client address only.
        var client = ClientAddress.Resolve(
            http.Connection.RemoteIpAddress?.ToString(),
            http.Request.Headers["X-Forwarded-For"].ToString(),
            options.Value.TrustedProxyHops);
        var key = SignInThrottle.Key(email, client);
        var attemptKey = SignInThrottle.AttemptKey(key);
        var logger = loggers.CreateLogger(IdentityLog.Category);

        // 3. Locked: spend the time of a hash, but don't count the attempt or extend the lock.
        if (await throttle.IsLockedAsync(key, cancellationToken))
        {
            hashing.VerifyDummy(password);
            AuthFailureLogging.Write(logger, AuthFailureReasons.Throttled, attemptKey);
            return Failure();
        }

        // 4 and 5. Always one hash: the user's, or the dummy for an unknown address. A deactivated
        // account fails after its hash is checked, so it takes as long as a wrong password.
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        PasswordCheck check;
        if (user is null)
        {
            hashing.VerifyDummy(password);
            check = PasswordCheck.Failed;
        }
        else
        {
            check = hashing.Verify(user.PasswordHash, password);
        }

        // 6. Unknown user, wrong password or deactivated: one generic failure.
        if (user is null || check == PasswordCheck.Failed || user.Status != FieldRules.Active)
        {
            await throttle.RecordFailureAsync(key, cancellationToken);
            AuthFailureLogging.Write(logger, AuthFailureReasons.InvalidCredentials, attemptKey);
            return Failure();
        }

        // 7. Success.
        if (check == PasswordCheck.SucceededRehashNeeded)
        {
            user.PasswordHash = hashing.Hash(password);
            user.UpdatedAt = time.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }

        await throttle.ClearAsync(key, cancellationToken);
        var session = issuer.Issue(user.Id, user.Role, user.TeamId, user.ManagedTeamId);
        IdentityLog.SignedIn(logger, user.Id);
        return TypedResults.Ok(session);
    }

    private static ProblemHttpResult Failure() =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, detail: GenericFailure);
}
