namespace TeamPulse.Challenges.Domain.Challenges;

/// <summary>Loads, adds and deletes <see cref="Challenge"/> aggregates. Additions are saved by the unit of work.</summary>
public interface IChallengeRepository
{
    #region Public methods

    /// <summary>The challenge with ID <paramref name="id"/>, read without tracking: challenges never change.</summary>
    /// <param name="id">The challenge ID.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The challenge, or null.</returns>
    Task<Challenge?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Adds a new challenge, inserted at the next save.</summary>
    /// <param name="challenge">The challenge.</param>
    void Add(Challenge challenge);

    /// <summary>
    /// Deletes the challenge at once, in its own statement. The enrollments' foreign key
    /// (<c>ON DELETE RESTRICT</c>) refuses it when somebody has joined, also when a join commits at the
    /// same moment (research R2).
    /// </summary>
    /// <param name="id">The challenge ID.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>Whether it was deleted, not found, or refused because somebody joined.</returns>
    Task<ChallengeDeletion> DeleteAsync(Guid id, CancellationToken cancellationToken);

    #endregion
}
