using TeamPulse.BuildingBlocks.Security;
using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>
/// A visitor registers as an employee of an existing team and is signed in straight away (US3,
/// FR-001 to FR-007).
/// </summary>
public sealed class RegisterUserHandler
{
    #region Constants and fields

    /// <summary>The conflict detail. It says only that the address is taken, nothing about the account.</summary>
    public const string DuplicateEmail = "An account with this email address already exists.";

    /// <summary>Checks that the team exists.</summary>
    private readonly ITeamRepository _teams;

    /// <summary>Checks the address and adds the account.</summary>
    private readonly IUserRepository _users;

    /// <summary>Saves the account.</summary>
    private readonly IIdentityUnitOfWork _unitOfWork;

    /// <summary>Hashes the password.</summary>
    private readonly PasswordHashing _hashing;

    /// <summary>Issues the session token.</summary>
    private readonly TokenIssuer _issuer;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>user_registered</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="teams">Checks that the team exists.</param>
    /// <param name="users">Checks the address and adds the account.</param>
    /// <param name="unitOfWork">Saves the account.</param>
    /// <param name="hashing">Hashes the password.</param>
    /// <param name="issuer">Issues the session token.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="IdentityLog.Category"/> logger.</param>
    public RegisterUserHandler(
        ITeamRepository teams,
        IUserRepository users,
        IIdentityUnitOfWork unitOfWork,
        PasswordHashing hashing,
        TokenIssuer issuer,
        TimeProvider time,
        ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _teams = teams;
        _users = users;
        _unitOfWork = unitOfWork;
        _hashing = hashing;
        _issuer = issuer;
        _time = time;
        _logger = loggers.CreateLogger(IdentityLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Registers the visitor.</summary>
    /// <param name="command">The registration.</param>
    /// <param name="cancellationToken">Cancels the registration.</param>
    /// <returns>A session for the new account, field errors, or a conflict when the address is taken.</returns>
    public async Task<Result<SessionResponse>> HandleAsync(RegistrationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var errors = new FieldErrors();
        var email = FieldRules.Email(command.Email, errors);
        var displayName = FieldRules.DisplayName(command.DisplayName, errors);
        var password = FieldRules.RegistrationPassword(command.Password, errors);
        var teamId = FieldRules.TeamId(command.TeamId, errors);
        if (teamId is { } id && !await _teams.ExistsAsync(id, cancellationToken))
        {
            errors.Add("teamId", FieldRules.TeamIdMessage);
        }

        if (errors.HasErrors || email is null || displayName is null || password is null || teamId is null)
        {
            return Failure.Validation(errors);
        }

        if (await _users.EmailExistsAsync(email, cancellationToken))
        {
            return Failure.Conflict(DuplicateEmail);
        }

        var user = User.Register(email, displayName, _hashing.Hash(password), teamId.Value, _time.GetUtcNow());
        _users.Add(user);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // The same address registered at the same moment.
            return Failure.Conflict(DuplicateEmail);
        }

        IdentityLog.UserRegistered(_logger, user.Id, user.TeamId);
        return SessionResponse.From(_issuer.Issue(user.Id, user.Role.Value, user.TeamId, managedTeamId: null));
    }

    #endregion
}
