using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Persistence.Outbox;

namespace TeamPulse.BuildingBlocks.Tests.Outbox;

/// <summary>A context that maps only the outbox table, for tests that never open a connection.</summary>
public sealed class OutboxTestContext : DbContext
{
    #region Constructors

    /// <summary>A context on a placeholder connection string; adding entities never connects.</summary>
    public OutboxTestContext()
        : base(new DbContextOptionsBuilder<OutboxTestContext>().UseNpgsql("Host=never-opened").Options)
    {
    }

    /// <summary>A context with the given options, for hosts that register it.</summary>
    /// <param name="options">The options.</param>
    public OutboxTestContext(DbContextOptions<OutboxTestContext> options)
        : base(options)
    {
    }

    #endregion

    #region Protected methods

    /// <summary>Maps the outbox table.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddTeamPulseOutbox();

    #endregion
}
