using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Enrollments;
using TeamPulse.Challenges.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Challenges.Infrastructure.Persistence;

/// <summary>
/// The Challenge service's own database (data-model.md sections 1 to 3): <c>challenges</c>,
/// <c>enrollments</c> and the service's <c>outbox_messages</c>, so an enrollment and its
/// <c>ChallengeJoined</c> commit in one transaction (FR-006, D20).
/// </summary>
public sealed class ChallengeDbContext : DbContext
{
    #region Constructors

    /// <summary>Creates the context.</summary>
    /// <param name="options">The Npgsql options from <c>AddTeamPulsePostgres</c>.</param>
    public ChallengeDbContext(DbContextOptions<ChallengeDbContext> options)
        : base(options)
    {
    }

    #endregion

    #region Properties

    /// <summary>The <c>challenges</c> table.</summary>
    public DbSet<Challenge> Challenges => Set<Challenge>();

    /// <summary>The <c>enrollments</c> table.</summary>
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();

    /// <summary>The <c>outbox_messages</c> table.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    #endregion

    #region Protected methods

    /// <summary>Applies the challenge and enrollment mappings and the shared outbox mapping.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfiguration(new ChallengeConfiguration());
        modelBuilder.ApplyConfiguration(new EnrollmentConfiguration());
        modelBuilder.AddTeamPulseOutbox();
    }

    #endregion
}
