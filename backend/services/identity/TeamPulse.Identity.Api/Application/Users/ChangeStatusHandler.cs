using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;

namespace TeamPulse.Identity.Application.Users;

/// <summary>An administrator deactivates or reactivates a user (US4, FR-022, FR-023).</summary>
public sealed class ChangeStatusHandler
{
    #region Constants and fields

    /// <summary>Runs the change under the administrator-change lock.</summary>
    private readonly AdministratorChange _change;

    /// <summary>Writes <c>status_changed</c>.</summary>
    private readonly ILogger _logger;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="change">Runs the change under the administrator-change lock.</param>
    /// <param name="loggers">Creates the <see cref="IdentityLog.Category"/> logger.</param>
    public ChangeStatusHandler(AdministratorChange change, ILoggerFactory loggers)
    {
        ArgumentNullException.ThrowIfNull(loggers);
        _change = change;
        _logger = loggers.CreateLogger(IdentityLog.Category);
    }

    #endregion

    #region Public methods

    /// <summary>Changes the status.</summary>
    /// <param name="userId">The target account.</param>
    /// <param name="status">The raw status.</param>
    /// <param name="caller">The administrator, for the audit event.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The user afterwards, field errors, not found, or a last-administrator conflict.</returns>
    public async Task<Result<AdminUser>> HandleAsync(Guid userId, string? status, CallerContext caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var errors = new FieldErrors();
        var newStatus = FieldRules.Status(status, errors);
        if (errors.HasErrors || newStatus is null)
        {
            return Failure.Validation(errors);
        }

        return await _change.RunAsync(
            userId,
            (user, otherAdmins, now) => user.ChangeStatus(newStatus, otherAdmins, now),
            user => IdentityLog.StatusChanged(_logger, user.Id, caller.UserId, user.Status.Value),
            cancellationToken);
    }

    #endregion
}
