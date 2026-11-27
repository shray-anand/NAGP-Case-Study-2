namespace TeamPulse.Identity.Application.Abstractions;

/// <summary>Saves the changes made to the aggregates the repositories loaded or added.</summary>
public interface IIdentityUnitOfWork
{
    #region Public methods

    /// <summary>Saves every pending change in one database round trip.</summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    /// <exception cref="DuplicateKeyException">A unique email address or team name is already taken.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Begins a transaction that later saves join.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The transaction, to commit or dispose.</returns>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Serialises every change that could affect the number of active administrators, until the
    /// current transaction ends (research R8). Call it inside <see cref="BeginTransactionAsync"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancels the wait for the lock.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task AcquireAdministratorChangeLockAsync(CancellationToken cancellationToken);

    #endregion
}
