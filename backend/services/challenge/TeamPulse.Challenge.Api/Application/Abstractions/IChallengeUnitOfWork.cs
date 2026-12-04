namespace TeamPulse.Challenges.Application.Abstractions;

/// <summary>
/// What the handlers need from persistence (D16): one save that records the aggregates' domain events
/// in the outbox in the same transaction (FR-006, D20). Infrastructure implements it, so
/// <c>Application/</c> never references <c>Infrastructure/</c>.
/// </summary>
public interface IChallengeUnitOfWork
{
    #region Public methods

    /// <summary>
    /// Maps every pending domain event to its integration event in the outbox, saves every change in
    /// one transaction, and wakes the outbox publisher once the change is committed.
    /// </summary>
    /// <param name="cancellationToken">Cancels the save.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    /// <exception cref="DuplicateEnrollmentException">The member had already joined: a concurrent join won (research R2).</exception>
    /// <exception cref="MissingChallengeException">The challenge was deleted meanwhile (research R2).</exception>
    Task SaveAsync(CancellationToken cancellationToken);

    #endregion
}
