using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="Habit"/> to the <c>habits</c> table (data-model.md section 1). The name is a
/// complex property, the other value objects are stored as their string values, CHECK constraints
/// repeat the lists and the status rules, and the Postgres <c>xmin</c> system column is the
/// concurrency token (research R7).
/// </summary>
public sealed class HabitConfiguration : IEntityTypeConfiguration<Habit>
{
    #region Constants and fields

    /// <summary>The own-list and active-count index: <c>(owner_id, status, created_at DESC, id DESC)</c>.</summary>
    public const string OwnerIndexName = "ix_habits_owner_status_created";

    /// <summary>The team-list index: <c>(team_id, visibility, status)</c>.</summary>
    public const string TeamIndexName = "ix_habits_team_visibility_status";

    /// <summary>The shadow property mapped to <c>xmin</c>.</summary>
    public const string VersionProperty = "Version";

    #endregion

    #region Public methods

    /// <summary>Configures the table, its columns, CHECK constraints, indexes and concurrency token.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<Habit> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var activityTypes = string.Join(", ", ActivityType.All.Select(t => $"'{t.Value}'"));
        builder.ToTable("habits", table =>
        {
            table.HasCheckConstraint("ck_habits_activity_type", $"activity_type IN ({activityTypes})");
            table.HasCheckConstraint("ck_habits_visibility", "visibility IN ('private', 'team-shared')");
            table.HasCheckConstraint("ck_habits_status", "status IN ('active', 'completed', 'archived')");
            // A completed habit has a completion date; an archived one keeps it only if it was completed first.
            table.HasCheckConstraint("ck_habits_completed_on", "(status = 'completed') = (completed_on IS NOT NULL) OR status = 'archived'");
            table.HasCheckConstraint("ck_habits_archived_at", "(status = 'archived') = (archived_at IS NOT NULL)");
        });

        builder.HasKey(h => h.Id).HasName("pk_habits");
        builder.Property(h => h.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(h => h.OwnerId).HasColumnName("owner_id");
        builder.Property(h => h.TeamId).HasColumnName("team_id");
        // A complex property rather than a conversion, so queries can filter on the name's text (ILIKE).
        builder.ComplexProperty(h => h.Name, name =>
            name.Property(n => n.Value).HasColumnName("name").HasMaxLength(HabitName.MaxLength).IsRequired());
        builder.Property(h => h.Description).HasColumnName("description").HasMaxLength(HabitDescription.MaxLength)
            .HasConversion(description => description!.Value, value => HabitDescription.Create(value)!);
        builder.Property(h => h.ActivityType).HasColumnName("activity_type").HasMaxLength(ActivityType.MaxLength).IsRequired()
            .HasConversion(type => type.Value, value => ActivityType.Parse(value));
        builder.Property(h => h.Visibility).HasColumnName("visibility").HasMaxLength(Visibility.MaxLength).IsRequired()
            .HasConversion(visibility => visibility.Value, value => Visibility.Parse(value));
        builder.Property(h => h.Status).HasColumnName("status").HasMaxLength(HabitStatus.MaxLength).IsRequired()
            .HasConversion(status => status.Value, value => HabitStatus.Parse(value));
        builder.Property(h => h.CreatedAt).HasColumnName("created_at");
        builder.Property(h => h.UpdatedAt).HasColumnName("updated_at");
        builder.Property(h => h.CompletedOn).HasColumnName("completed_on");
        builder.Property(h => h.ArchivedAt).HasColumnName("archived_at");
        builder.Ignore(h => h.DomainEvents);

        // Npgsql maps a uint row version to the xmin system column, which migrations never create.
        builder.Property<uint>(VersionProperty).IsRowVersion();

        builder.HasIndex(h => new { h.OwnerId, h.Status, h.CreatedAt, h.Id })
            .IsDescending(false, false, true, true)
            .HasDatabaseName(OwnerIndexName);
        builder.HasIndex(h => new { h.TeamId, h.Visibility, h.Status }).HasDatabaseName(TeamIndexName);
    }

    #endregion
}
