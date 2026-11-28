namespace TeamPulse.Habits.Application;

/// <summary>
/// What the handlers need from persistence (D16): one save that records the aggregates' domain
/// events in the outbox in the same transaction (FR-022), and the per-owner lock for the active-habit
/// limit (research R7). Infrastructure implements it, so <c>Application/</c> never references
/// <c>Infrastructure/</c>.
/// </summary>
public interface IHabitUnitOfWork
{
    #region Public methods

    /// <summary>
    /// Maps every pending domain event to its integration event in the outbox, saves every change in
    /// one round trip, and wakes the outbox publisher once the change is committed.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    /// <exception cref="ConcurrencyConflictException">Another request changed the habit at the same moment.</exception>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Begins a transaction that later saves join.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The transaction, to commit or dispose.</returns>
    Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Serialises habit creation for one owner until the current transaction ends, so two
    /// simultaneous creates can't pass the 50-active check together (FR-008, research R7). Call it
    /// inside <see cref="BeginTransactionAsync"/>.
    /// </summary>
    /// <param name="ownerId">The owner.</param>
    /// <param name="cancellationToken">Cancels the wait for the lock.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task AcquireOwnerLockAsync(Guid ownerId, CancellationToken cancellationToken);

    #endregion
}
