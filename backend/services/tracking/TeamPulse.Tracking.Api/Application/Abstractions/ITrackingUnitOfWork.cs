namespace TeamPulse.Tracking.Application.Abstractions;

/// <summary>
/// What the handlers need from persistence (D16): one save that records the entries' domain events in
/// the outbox in the same transaction (FR-022), and a reset for the one retry after a lost race
/// (research R9). Infrastructure implements it.
/// </summary>
public interface ITrackingUnitOfWork
{
    #region Public methods

    /// <summary>
    /// Maps every pending domain event to its integration event in the outbox, saves every change in
    /// one transaction, and wakes the outbox publisher.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    /// <exception cref="DuplicateKeyException">A concurrent request created the same day's entry first.</exception>
    /// <exception cref="ConcurrencyConflictException">A concurrent request changed the entry after it was loaded.</exception>
    Task SaveAsync(CancellationToken cancellationToken);

    /// <summary>Forgets every loaded and pending change, so a retry starts from the database's state.</summary>
    void Reset();

    #endregion
}
