using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;
using TeamPulse.Identity.Domain.Teams;

namespace TeamPulse.Identity.Application.Users;

/// <summary>An administrator changes a user's role and managed team (US4, FR-020, FR-021, FR-023).</summary>
public sealed class ChangeRoleHandler
{
    #region Constants and fields

    /// <summary>Checks that the managed team exists.</summary>
    private readonly ITeamRepository _teams;

    /// <summary>Runs the change under the administrator-change lock.</summary>
    private readonly AdministratorChange _change;

    /// <summary>Writes <c>role_changed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="teams">Checks that the managed team exists.</param>
    /// <param name="change">Runs the change under the administrator-change lock.</param>
    /// <param name="loggers">Creates the <see cref="IdentityLog.Category"/> logger.</param>
    public ChangeRoleHandler(ITeamRepository teams, AdministratorChange change, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _teams = teams;
        _change = change;
        _logger = loggers.CreateLogger(IdentityLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Changes the role.</summary>
    /// <param name="userId">The target account.</param>
    /// <param name="role">The raw role.</param>
    /// <param name="managedTeamId">The raw managed team ID; required for managers, ignored otherwise.</param>
    /// <param name="caller">The administrator, for the audit event.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The user afterwards, field errors, not found, or a last-administrator conflict.</returns>
    public async Task<Result<AdminUser>> HandleAsync(
        Guid userId, string? role, string? managedTeamId, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var errors = new FieldErrors();
        var newRole = FieldRules.Role(role, errors);
        var managed = FieldRules.ManagedTeamId(newRole, managedTeamId, errors);
        if (managed is { } teamId && !await _teams.ExistsAsync(teamId, cancellationToken))
        {
            errors.Add("managedTeamId", FieldRules.ManagedTeamIdMessage);
        }

        if (errors.HasErrors || newRole is null)
        {
            return Failure.Validation(errors);
        }

        return await _change.RunAsync(
            userId,
            (user, otherAdmins, now) => user.ChangeRole(newRole, managed, otherAdmins, now),
            user => IdentityLog.RoleChanged(_logger, user.Id, caller.UserId, user.Role.Value),
            cancellationToken);
    }

    #endregion
}
