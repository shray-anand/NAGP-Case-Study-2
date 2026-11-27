using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.Security;
using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Application.Accounts;

/// <summary>
/// Creates the initial team and administrator once (FR-028, FR-030). A user with the configured
/// email address, whatever its role, means it is already done; restarts never change the password.
/// </summary>
public sealed class EnsureInitialAdministratorHandler
{
    #region Constants and fields

    /// <summary>The configured administrator.</summary>
    private readonly InitialAdminOptions _options;

    /// <summary>Checks and adds the account.</summary>
    private readonly IUserRepository _users;

    /// <summary>Finds or adds the administration team.</summary>
    private readonly ITeamRepository _teams;

    /// <summary>Saves both in one transaction.</summary>
    private readonly IIdentityUnitOfWork _unitOfWork;

    /// <summary>Hashes the configured password.</summary>
    private readonly PasswordHashing _hashing;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>initial_admin_created</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="options">The configured administrator, validated at startup.</param>
    /// <param name="users">Checks and adds the account.</param>
    /// <param name="teams">Finds or adds the administration team.</param>
    /// <param name="unitOfWork">Saves both in one transaction.</param>
    /// <param name="hashing">Hashes the configured password.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="IdentityLog.Category"/> logger.</param>
    public EnsureInitialAdministratorHandler(
        IOptions<InitialAdminOptions> options,
        IUserRepository users,
        ITeamRepository teams,
        IIdentityUnitOfWork unitOfWork,
        PasswordHashing hashing,
        TimeProvider time,
        ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggers);
        _options = options.Value;
        _users = users;
        _teams = teams;
        _unitOfWork = unitOfWork;
        _hashing = hashing;
        _time = time;
        _logger = loggers.CreateLogger(IdentityLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Creates the administrator unless the address exists. A duplicate from a second task doing the
    /// same at the same moment counts as already done.
    /// </summary>
    /// <param name="cancellationToken">Cancels startup.</param>
    /// <returns>A task that completes when the administrator exists.</returns>
    public async Task HandleAsync(CancellationToken cancellationToken)
    {
        var email = EmailAddress.Create(_options.Email);
        if (await _users.EmailExistsAsync(email, cancellationToken))
        {
            return;
        }

        var now = _time.GetUtcNow();
        try
        {
            await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
            var team = await _teams.FindByNameAsync(_options.TeamName, cancellationToken);
            if (team is null)
            {
                team = Team.Create(_options.TeamName, now);
                _teams.Add(team);
            }

            var admin = User.CreateAdministrator(email, InitialAdminOptions.DisplayName, _hashing.Hash(_options.Password), team.Id, now);
            _users.Add(admin);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            IdentityLog.InitialAdminCreated(_logger, admin.Id, team.Id);
        }
        catch (DuplicateKeyException)
        {
            // Another task created the team or the administrator first.
        }
    }

    #endregion
}
