using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Tracking.Infrastructure.Persistence;

/// <summary>
/// Event Tracking's own database (data-model.md sections 2 and 3): <c>activity_entries</c> and the
/// service's <c>outbox_messages</c>, so an entry and its event commit in one transaction (FR-022, D20).
/// </summary>
public sealed class TrackingDbContext : DbContext
{
    #region Constructors

    /// <summary>Creates the context.</summary>
    /// <param name="options">The Npgsql options from <c>AddTeamPulsePostgres</c>.</param>
    public TrackingDbContext(DbContextOptions<TrackingDbContext> options)
        : base(options)
    {
    }

    #endregion

    #region Properties

    /// <summary>The <c>activity_entries</c> table.</summary>
    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();

    /// <summary>The <c>outbox_messages</c> table.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    #endregion

    #region Protected methods

    /// <summary>Applies the entry mapping and the shared outbox mapping.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfiguration(new ActivityEntryConfiguration());
        modelBuilder.AddTeamPulseOutbox();
    }

    #endregion
}
