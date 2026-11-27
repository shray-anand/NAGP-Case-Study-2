using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;
using TeamPulse.Identity.Domain.Teams;

namespace TeamPulse.Identity.Application.Teams;

/// <summary>An administrator creates a team with a name unique ignoring case (US2, FR-016).</summary>
public sealed class CreateTeamHandler
{
    #region Constants and fields

    /// <summary>The conflict detail.</summary>
    public const string DuplicateName = "A team with this name already exists.";

    /// <summary>Checks the name and adds the team.</summary>
    private readonly ITeamRepository _teams;

    /// <summary>Saves the team.</summary>
    private readonly IIdentityUnitOfWork _unitOfWork;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    /// <summary>Writes <c>team_created</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="teams">Checks the name and adds the team.</param>
    /// <param name="unitOfWork">Saves the team.</param>
    /// <param name="time">The clock.</param>
    /// <param name="loggers">Creates the <see cref="IdentityLog.Category"/> logger.</param>
    public CreateTeamHandler(ITeamRepository teams, IIdentityUnitOfWork unitOfWork, TimeProvider time, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _teams = teams;
        _unitOfWork = unitOfWork;
        _time = time;
        _logger = loggers.CreateLogger(IdentityLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Creates the team.</summary>
    /// <param name="name">The raw name.</param>
    /// <param name="caller">The administrator, for the audit event.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The new team, field errors, or a conflict when the name is taken.</returns>
    public async Task<Result<AdminTeam>> HandleAsync(string? name, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var errors = new FieldErrors();
        var validName = FieldRules.TeamName(name, errors);
        if (errors.HasErrors || validName is null)
        {
            return Failure.Validation(errors);
        }

        if (await _teams.FindByNameAsync(validName, cancellationToken) is not null)
        {
            return Failure.Conflict(DuplicateName);
        }

        var team = Team.Create(validName, _time.GetUtcNow());
        _teams.Add(team);
        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateKeyException)
        {
            // Another administrator created the same name at the same moment.
            return Failure.Conflict(DuplicateName);
        }

        IdentityLog.TeamCreated(_logger, team.Id, caller.UserId);
        return new AdminTeam(team.Id, team.Name, 0, team.CreatedAt);
    }

    #endregion
}
