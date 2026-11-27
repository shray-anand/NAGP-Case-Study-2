using TeamPulse.Identity.Application.Abstractions;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Application.Validation;
using TeamPulse.Identity.Domain.Common;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Application.Users;

/// <summary>
/// Runs one role or status change (research R8). Role and status changes take effect at the user's
/// next sign-in: sessions issued earlier keep their claims until they expire (FR-024).
/// </summary>
public sealed class AdministratorChange
{
    #region Constants and fields

    /// <summary>Loads the target and counts the other administrators.</summary>
    private readonly IUserRepository _users;

    /// <summary>Reads the changed user back.</summary>
    private readonly IUserQueries _queries;

    /// <summary>Holds the transaction and the lock.</summary>
    private readonly IIdentityUnitOfWork _unitOfWork;

    /// <summary>The clock.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the runner.</summary>
    /// <param name="users">Loads the target and counts the other administrators.</param>
    /// <param name="queries">Reads the changed user back.</param>
    /// <param name="unitOfWork">Holds the transaction and the lock.</param>
    /// <param name="time">The clock.</param>
    public AdministratorChange(IUserRepository users, IUserQueries queries, IIdentityUnitOfWork unitOfWork, TimeProvider time)
    {
        _users = users;
        _queries = queries;
        _unitOfWork = unitOfWork;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Takes the administrator-change lock in a transaction, loads the target (404), applies the
    /// change, whose aggregate rules may refuse it (400 or 409), and saves. The audit event is
    /// written only when something changed, after the commit.
    /// </summary>
    /// <param name="userId">The target account.</param>
    /// <param name="apply">Applies the change to the aggregate, given the number of other active administrators and the time; returns whether anything changed.</param>
    /// <param name="logChange">Writes the audit event for the changed user.</param>
    /// <param name="cancellationToken">Cancels the change.</param>
    /// <returns>The user as stored afterwards, or the failure.</returns>
    public async Task<Result<AdminUser>> RunAsync(
        Guid userId,
        Func<User, int, DateTimeOffset, bool> apply,
        Action<User> logChange,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(logChange);

        bool changed;
        User? user;
        await using (var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            await _unitOfWork.AcquireAdministratorChangeLockAsync(cancellationToken);
            user = await _users.FindByIdAsync(userId, cancellationToken);
            if (user is null)
            {
                return Failure.NotFound();
            }

            var otherActiveAdministrators = await _users.CountOtherActiveAdministratorsAsync(userId, cancellationToken);
            try
            {
                changed = apply(user, otherActiveAdministrators, _time.GetUtcNow());
            }
            catch (DomainException e) when (e.Rule == DomainRule.LastAdministrator)
            {
                return Failure.Conflict(User.LastAdministratorDetail);
            }
            catch (DomainException e) when (e.Rule == DomainRule.ManagedTeamRequired)
            {
                return Failure.Validation("managedTeamId", FieldRules.ManagedTeamIdMessage);
            }

            if (changed)
            {
                await _unitOfWork.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        if (changed)
        {
            logChange(user);
        }

        return (await _queries.FindAsync(userId, cancellationToken))!;
    }

    #endregion
}
