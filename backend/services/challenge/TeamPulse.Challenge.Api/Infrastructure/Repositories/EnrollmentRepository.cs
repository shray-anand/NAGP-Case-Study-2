using Microsoft.EntityFrameworkCore;
using TeamPulse.Challenges.Domain.Enrollments;
using TeamPulse.Challenges.Infrastructure.Persistence;

namespace TeamPulse.Challenges.Infrastructure.Repositories;

/// <summary>The EF Core <see cref="IEnrollmentRepository"/>.</summary>
public sealed class EnrollmentRepository : IEnrollmentRepository
{
    #region Constants and fields

    /// <summary>The request's context, shared with the unit of work.</summary>
    private readonly ChallengeDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the repository.</summary>
    /// <param name="db">The request's context, shared with the unit of work.</param>
    public EnrollmentRepository(ChallengeDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<Enrollment?> FindAsync(Guid challengeId, Guid userId, CancellationToken cancellationToken) =>
        _db.Enrollments.AsNoTracking().FirstOrDefaultAsync(e => e.ChallengeId == challengeId && e.UserId == userId, cancellationToken);

    /// <inheritdoc />
    public void Add(Enrollment enrollment) => _db.Enrollments.Add(enrollment);

    #endregion
}
