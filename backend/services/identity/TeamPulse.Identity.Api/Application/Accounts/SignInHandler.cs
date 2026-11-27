using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Security;
using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>
/// Signs a user in (FR-008 to FR-015, research R6). Every failure gets the same response and runs
/// one password hash, so neither the body nor the timing says why it failed.
/// </summary>
public sealed class SignInHandler
{
    #region Constants and fields

    /// <summary>The one detail of every failed sign-in.</summary>
    public const string GenericFailure =
        "The email address or password is incorrect, or sign-in is temporarily blocked. Try again later.";

    /// <summary>Loads the account by email address.</summary>
    private readonly IUserRepository _users;

    /// <summary>Saves a replaced password hash.</summary>
    private readonly IIdentityUnitOfWork _unitOfWork;

    /// <summary>Counts failures per email and client address.</summary>
    private readonly ISignInThrottle _throttle;

    /// <summary>Checks the password.</summary>
    private readonly PasswordHashing _hashing;

    /// <summary>Issues the session token.</summary>
    private readonly TokenIssuer _issuer;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>signed_in</c> and <c>auth_failed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="users">Loads the account by email address.</param>
    /// <param name="unitOfWork">Saves a replaced password hash.</param>
    /// <param name="throttle">Counts failures per email and client address.</param>
    /// <param name="hashing">Checks the password.</param>
    /// <param name="issuer">Issues the session token.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="IdentityLog.Category"/> logger.</param>
    public SignInHandler(
        IUserRepository users,
        IIdentityUnitOfWork unitOfWork,
        ISignInThrottle throttle,
        PasswordHashing hashing,
        TokenIssuer issuer,
        TimeProvider time,
        ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _users = users;
        _unitOfWork = unitOfWork;
        _throttle = throttle;
        _hashing = hashing;
        _issuer = issuer;
        _time = time;
        _logger = loggers.CreateLogger(IdentityLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Runs one sign-in attempt.</summary>
    /// <param name="command">The attempt.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <returns>A session, a validation failure, or the generic unauthorized failure.</returns>
    public async Task<Result<SessionResponse>> HandleAsync(SignInCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. A malformed request isn't a failed sign-in: no throttle row, no auth_failed.
        var errors = new FieldErrors();
        var email = FieldRules.Email(command.Email, errors);
        var password = FieldRules.SignInPassword(command.Password, errors);
        if (errors.HasErrors || email is null || password is null)
        {
            return Failure.Validation(errors);
        }

        // 2. The throttle key covers this email address from this client address only.
        var key = SignInThrottleKey.Key(email.Value, command.ClientAddress);
        var attemptKey = SignInThrottleKey.AttemptKey(key);

        // 3. Locked: spend the time of a hash, but don't count the attempt or extend the lock.
        if (await _throttle.IsLockedAsync(key, cancellationToken))
        {
            _hashing.VerifyDummy(password);
            AuthFailureLogging.Write(_logger, AuthFailureReasons.Throttled, attemptKey);
            return Failure.Unauthorized(GenericFailure);
        }

        // 4 and 5. Always one hash: the user's, or the dummy for an unknown address. A deactivated
        // account fails after its hash is checked, so it takes as long as a wrong password.
        var user = await _users.FindByEmailAsync(email, cancellationToken);
        PasswordCheck check;
        if (user is null)
        {
            _hashing.VerifyDummy(password);
            check = PasswordCheck.Failed;
        }
        else
        {
            check = _hashing.Verify(user.PasswordHash, password);
        }

        // 6. Unknown user, wrong password or deactivated: one generic failure.
        if (user is null || check == PasswordCheck.Failed || !user.CanSignIn)
        {
            await _throttle.RecordFailureAsync(key, cancellationToken);
            AuthFailureLogging.Write(_logger, AuthFailureReasons.InvalidCredentials, attemptKey);
            return Failure.Unauthorized(GenericFailure);
        }

        // 7. Success.
        if (check == PasswordCheck.SucceededRehashNeeded)
        {
            user.ReplacePasswordHash(_hashing.Hash(password), _time.GetUtcNow());
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await _throttle.ClearAsync(key, cancellationToken);
        var session = SessionResponse.From(_issuer.Issue(user.Id, user.Role.Value, user.TeamId, user.ManagedTeamId));
        IdentityLog.SignedIn(_logger, user.Id);
        return session;
    }

    #endregion
}
