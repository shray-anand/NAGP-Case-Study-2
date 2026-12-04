namespace TeamPulse.Challenges.Domain.Enrollments;

/// <summary>Loads and adds <see cref="Enrollment"/> aggregates. Additions are saved by the unit of work.</summary>
public interface IEnrollmentRepository
{
    #region Public methods

    /// <summary>The member's enrollment in a challenge, read without tracking, or null when they haven't joined.</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="userId">The member's token <c>sub</c>.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The enrollment, or null.</returns>
    Task<Enrollment?> FindAsync(Guid challengeId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Adds a new enrollment, inserted at the next save.</summary>
    /// <param name="enrollment">The enrollment.</param>
    void Add(Enrollment enrollment);

    #endregion
}
