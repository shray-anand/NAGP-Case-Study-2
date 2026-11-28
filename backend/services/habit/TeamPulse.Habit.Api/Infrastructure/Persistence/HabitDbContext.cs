using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.Habits.Domain.Habits;
using TeamPulse.Habits.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Habits.Infrastructure.Persistence;

/// <summary>
/// The Habit service's own database (data-model.md sections 1 and 3): <c>habits</c> and the service's
/// <c>outbox_messages</c>, so a habit change and its events commit in one transaction (FR-022, D20).
/// </summary>
public sealed class HabitDbContext : DbContext
{
    #region Constructors

    /// <summary>Creates the context.</summary>
    /// <param name="options">The Npgsql options from <c>AddTeamPulsePostgres</c>.</param>
    public HabitDbContext(DbContextOptions<HabitDbContext> options)
        : base(options)
    {
    }

    #endregion

    #region Properties

    /// <summary>The <c>habits</c> table.</summary>
    public DbSet<Habit> Habits => Set<Habit>();

    /// <summary>The <c>outbox_messages</c> table.</summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    #endregion

    #region Protected methods

    /// <summary>Applies the habit mapping and the shared outbox mapping.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfiguration(new HabitConfiguration());
        modelBuilder.AddTeamPulseOutbox();
    }

    #endregion
}
