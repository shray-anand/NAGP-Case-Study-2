using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Enrollments;

namespace TeamPulse.Challenges.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="Enrollment"/> to the <c>enrollments</c> table (data-model.md section 2, research R2).
/// A unique index makes "one enrollment per member per challenge" the database's guarantee, and the
/// foreign key to <c>challenges</c> with <c>ON DELETE RESTRICT</c> makes a delete and a first join
/// exclusive: whichever commits second fails.
/// </summary>
public sealed class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    #region Constants and fields

    /// <summary>The unique index on <c>(challenge_id, user_id)</c>.</summary>
    public const string UniqueIndexName = "ux_enrollments_challenge_user";

    /// <summary>The foreign key to <c>challenges</c>.</summary>
    public const string ChallengeForeignKeyName = "fk_enrollments_challenges";

    /// <summary>The caller's-enrollments index: <c>(user_id, challenge_id)</c>.</summary>
    public const string UserIndexName = "ix_enrollments_user_challenge";

    #endregion

    #region Public methods

    /// <summary>Configures the table, its columns, the unique index, the foreign key and the user index.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<Enrollment> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("enrollments");
        builder.HasKey(e => e.Id).HasName("pk_enrollments");
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.ChallengeId).HasColumnName("challenge_id");
        builder.Property(e => e.UserId).HasColumnName("user_id");
        builder.Property(e => e.TeamId).HasColumnName("team_id");
        builder.Property(e => e.JoinedOn).HasColumnName("joined_on");
        builder.Property(e => e.JoinedAt).HasColumnName("joined_at");
        builder.Ignore(e => e.DomainEvents);

        builder.HasOne<Challenge>()
            .WithMany()
            .HasForeignKey(e => e.ChallengeId)
            .HasConstraintName(ChallengeForeignKeyName)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.ChallengeId, e.UserId }).IsUnique().HasDatabaseName(UniqueIndexName);
        builder.HasIndex(e => new { e.UserId, e.ChallengeId }).HasDatabaseName(UserIndexName);
    }

    #endregion
}
