using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Infrastructure.Persistence;
using TeamPulse.Challenges.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Challenges.Infrastructure.Repositories;

/// <summary>The EF Core <see cref="IChallengeRepository"/>. Deleting is one <c>ExecuteDelete</c> statement.</summary>
public sealed class ChallengeRepository : IChallengeRepository
{
    #region Constants and fields

    /// <summary>The request's context, shared with the unit of work.</summary>
    private readonly ChallengeDbContext _db;

    #endregion

    #region Constructors

    /// <summary>Creates the repository.</summary>
    /// <param name="db">The request's context, shared with the unit of work.</param>
    public ChallengeRepository(ChallengeDbContext db)
    {
        _db = db;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public Task<Challenge?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Challenges.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    /// <inheritdoc />
    public void Add(Challenge challenge) => _db.Challenges.Add(challenge);

    /// <inheritdoc />
    public async Task<ChallengeDeletion> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _db.Challenges.Where(c => c.Id == id).ExecuteDeleteAsync(cancellationToken);
            return deleted == 0 ? ChallengeDeletion.NotFound : ChallengeDeletion.Deleted;
        }
        catch (Exception e) when (e.IsForeignKeyViolation(EnrollmentConfiguration.ChallengeForeignKeyName))
        {
            return ChallengeDeletion.HasParticipants;
        }
    }

    #endregion
}
