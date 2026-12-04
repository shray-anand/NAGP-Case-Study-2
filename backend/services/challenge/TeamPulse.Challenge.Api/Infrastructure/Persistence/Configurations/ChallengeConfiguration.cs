using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="Challenge"/> to the <c>challenges</c> table (data-model.md section 1). The name is a
/// complex property, the other value objects are stored as their values, and CHECK constraints repeat
/// the activity type list and the date and target rules. Nothing changes after insert, so there is no
/// concurrency token.
/// </summary>
public sealed class ChallengeConfiguration : IEntityTypeConfiguration<Challenge>
{
    #region Constants and fields

    /// <summary>The list-order index: <c>(start_date, id)</c>.</summary>
    public const string StartIndexName = "ix_challenges_start_date_id";

    /// <summary>The status-filter index: <c>(end_date)</c>.</summary>
    public const string EndIndexName = "ix_challenges_end_date";

    #endregion

    #region Public methods

    /// <summary>Configures the table, its columns, CHECK constraints and indexes.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<Challenge> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var activityTypes = string.Join(", ", ActivityType.All.Select(t => $"'{t.Value}'"));
        builder.ToTable("challenges", table =>
        {
            table.HasCheckConstraint("ck_challenges_activity_type", $"activity_type IN ({activityTypes})");
            table.HasCheckConstraint("ck_challenges_end_date", "end_date >= start_date");
            table.HasCheckConstraint("ck_challenges_duration", $"end_date - start_date + 1 <= {ChallengeWindow.MaxDays}");
            table.HasCheckConstraint("ck_challenges_target", "target >= 1 AND target <= end_date - start_date + 1");
        });

        builder.HasKey(c => c.Id).HasName("pk_challenges");
        builder.Property(c => c.Id).HasColumnName("id").ValueGeneratedNever();
        // A complex property rather than a conversion, like Habit's name.
        builder.ComplexProperty(c => c.Name, name =>
            name.Property(n => n.Value).HasColumnName("name").HasMaxLength(ChallengeName.MaxLength).IsRequired());
        builder.Property(c => c.Description).HasColumnName("description").HasMaxLength(ChallengeDescription.MaxLength)
            .HasConversion(description => description!.Value, value => ChallengeDescription.Create(value)!);
        builder.Property(c => c.ActivityType).HasColumnName("activity_type").HasMaxLength(ActivityType.MaxLength).IsRequired()
            .HasConversion(type => type.Value, value => ActivityType.Parse(value));
        builder.Property(c => c.StartDate).HasColumnName("start_date");
        builder.Property(c => c.EndDate).HasColumnName("end_date");
        builder.Property(c => c.Target).HasColumnName("target").HasColumnType("smallint").HasConversion<short>();
        builder.Property(c => c.CreatedBy).HasColumnName("created_by");
        builder.Property(c => c.CreatedAt).HasColumnName("created_at");
        builder.Ignore(c => c.Window);
        builder.Ignore(c => c.DayCount);
        builder.Ignore(c => c.LastDayToJoin);
        builder.Ignore(c => c.DomainEvents);

        builder.HasIndex(c => new { c.StartDate, c.Id }).HasDatabaseName(StartIndexName);
        builder.HasIndex(c => c.EndDate).HasDatabaseName(EndIndexName);
    }

    #endregion
}
