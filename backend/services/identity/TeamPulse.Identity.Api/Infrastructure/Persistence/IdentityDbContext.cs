using Microsoft.EntityFrameworkCore;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;
using TeamPulse.Identity.Infrastructure.Persistence.Configurations;

namespace TeamPulse.Identity.Infrastructure.Persistence;

/// <summary>
/// Identity's own database (research R4). The mappings live in <c>Configurations/</c>: tables and
/// columns use <c>snake_case</c> names, value objects are stored as their string values, and CHECK
/// constraints repeat the role, status and manager rules in the database.
/// </summary>
public sealed class IdentityDbContext : DbContext
{
    #region Constructors

    /// <summary>Creates the context.</summary>
    /// <param name="options">The Npgsql options from <c>AddTeamPulsePostgres</c>.</param>
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options)
        : base(options)
    {
    }

    #endregion

    #region Properties

    /// <summary>The <c>teams</c> table.</summary>
    public DbSet<Team> Teams => Set<Team>();

    /// <summary>The <c>users</c> table.</summary>
    public DbSet<User> Users => Set<User>();

    /// <summary>The <c>sign_in_throttles</c> table.</summary>
    public DbSet<SignInThrottleRow> SignInThrottles => Set<SignInThrottleRow>();

    #endregion

    #region Protected methods

    /// <summary>Applies the table mappings.</summary>
    /// <param name="modelBuilder">The model builder.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfiguration(new TeamConfiguration());
        modelBuilder.ApplyConfiguration(new UserConfiguration());
        modelBuilder.ApplyConfiguration(new SignInThrottleRowConfiguration());
    }

    #endregion
}
