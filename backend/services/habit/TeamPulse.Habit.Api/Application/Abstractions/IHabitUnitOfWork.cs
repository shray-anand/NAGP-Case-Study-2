namespace TeamPulse.Habits.Application.Abstractions;

/// <summary>
/// What the handlers need from persistence (D16): one save that records the aggregates' domain
/// events in the outbox in the same transaction (FR-022), and a serializable unit for checks that
/// span rows, such as the active-habit limit (research R7, revised in R18). Infrastructure implements
/// it, so <c>Application/</c> never references <c>Infrastructure/</c>.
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

    /// <summary>
    /// Runs <paramref name="operation"/> in a serializable transaction and commits it. When the
    /// database refuses the commit because a concurrent transaction would make the result
    /// inconsistent, the operation runs again from scratch, so the check it makes holds under
    /// concurrency (FR-008: two simultaneous creates can't both pass the 50-active check).
    /// </summary>
    /// <typeparam name="T">The operation's result.</typeparam>
    /// <param name="operation">The reads, changes and <see cref="SaveAsync"/> to run as one unit.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The result of the attempt that committed.</returns>
    Task<T> ExecuteSerializableAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken);

    #endregion
}
