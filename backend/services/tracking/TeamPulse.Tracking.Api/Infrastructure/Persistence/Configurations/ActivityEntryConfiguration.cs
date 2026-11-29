using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="ActivityEntry"/> to the <c>activity_entries</c> table (data-model.md section 2). The
/// unique <c>(habit_id, activity_date)</c> index keeps one entry per habit per day (FR-014), and the
/// <c>xmin</c> system column is the concurrency token (research R9). There is no foreign key to the
/// habit: it lives in another service's database.
/// </summary>
public sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    #region Constants and fields

    /// <summary>Unique: one entry per habit per day. Matched to classify a lost race.</summary>
    public const string HabitDayIndexName = "ix_activity_entries_habit_date";

    /// <summary>The history list: <c>(owner_id, activity_date DESC, habit_id)</c>.</summary>
    public const string HistoryIndexName = "ix_activity_entries_owner_date_habit";

    /// <summary>The shadow property mapped to <c>xmin</c>.</summary>
    public const string VersionProperty = "Version";

    #endregion

    #region Public methods

    /// <summary>Configures the table, its columns, CHECK constraints, indexes and concurrency token.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<ActivityEntry> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var activityTypes = string.Join(", ", ActivityType.All.Select(t => $"'{t.Value}'"));
        builder.ToTable("activity_entries", table =>
        {
            table.HasCheckConstraint("ck_activity_entries_activity_type", $"activity_type IN ({activityTypes})");
            table.HasCheckConstraint("ck_activity_entries_status", "status IN ('done', 'missed')");
            table.HasCheckConstraint("ck_activity_entries_previous_status", "previous_status IS NULL OR (previous_status IN ('done', 'missed') AND previous_status <> status)");
        });

        builder.HasKey(e => e.Id).HasName("pk_activity_entries");
        builder.Property(e => e.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(e => e.OwnerId).HasColumnName("owner_id");
        builder.Property(e => e.TeamId).HasColumnName("team_id");
        builder.Property(e => e.HabitId).HasColumnName("habit_id");
        builder.Property(e => e.ActivityType).HasColumnName("activity_type").HasMaxLength(ActivityType.MaxLength).IsRequired()
            .HasConversion(type => type.Value, value => ActivityType.Parse(value));
        builder.Property(e => e.ActivityDate).HasColumnName("activity_date");
        builder.Property(e => e.Status).HasColumnName("status").HasMaxLength(EntryStatus.MaxLength).IsRequired()
            .HasConversion(status => status.Value, value => EntryStatus.Parse(value));
        builder.Property(e => e.PreviousStatus).HasColumnName("previous_status").HasMaxLength(EntryStatus.MaxLength)
            .HasConversion(status => status!.Value, value => EntryStatus.Parse(value));
        builder.Property(e => e.CreatedAt).HasColumnName("created_at");
        builder.Property(e => e.UpdatedAt).HasColumnName("updated_at");
        builder.Ignore(e => e.DomainEvents);

        // Npgsql maps a uint row version to the xmin system column, which migrations never create.
        builder.Property<uint>(VersionProperty).IsRowVersion();

        builder.HasIndex(e => new { e.HabitId, e.ActivityDate }).IsUnique().HasDatabaseName(HabitDayIndexName);
        builder.HasIndex(e => new { e.OwnerId, e.ActivityDate, e.HabitId })
            .IsDescending(false, true, false)
            .HasDatabaseName(HistoryIndexName);
    }

    #endregion
}
