using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TeamPulse.Identity.Data;

/// <summary>
/// Identity's own database (research R4). Tables and columns are mapped to <c>snake_case</c> names
/// explicitly. The CHECK constraints put the role, status and manager rules in the database as well
/// as in the code.
/// </summary>
public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<Team> Teams => Set<Team>();

    public DbSet<User> Users => Set<User>();

    public DbSet<SignInThrottleRow> SignInThrottles => Set<SignInThrottleRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<Team>(team =>
        {
            team.ToTable("teams");
            team.HasKey(t => t.Id).HasName("pk_teams");
            team.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
            team.Property(t => t.Name).HasColumnName("name").HasMaxLength(60).IsRequired();
            team.Property(t => t.NormalizedName).HasColumnName("normalized_name").HasMaxLength(60).IsRequired();
            team.Property(t => t.CreatedAt).HasColumnName("created_at");
            team.HasIndex(t => t.NormalizedName).IsUnique().HasDatabaseName("ix_teams_normalized_name");
        });

        modelBuilder.Entity<User>(user =>
        {
            user.ToTable("users", table =>
            {
                table.HasCheckConstraint("ck_users_role", "role IN ('employee', 'manager', 'admin')");
                table.HasCheckConstraint("ck_users_status", "status IN ('active', 'deactivated')");
                // FR-020: a manager has exactly one managed team, and nobody else has one.
                table.HasCheckConstraint("ck_users_managed_team", "(role = 'manager') = (managed_team_id IS NOT NULL)");
            });
            user.HasKey(u => u.Id).HasName("pk_users");
            user.Property(u => u.Id).HasColumnName("id").ValueGeneratedNever();
            user.Property(u => u.Email).HasColumnName("email").HasMaxLength(254).IsRequired();
            user.Property(u => u.DisplayName).HasColumnName("display_name").HasMaxLength(100).IsRequired();
            user.Property(u => u.PasswordHash).HasColumnName("password_hash").HasMaxLength(256).IsRequired();
            user.Property(u => u.Role).HasColumnName("role").HasMaxLength(16).IsRequired();
            user.Property(u => u.TeamId).HasColumnName("team_id");
            user.Property(u => u.ManagedTeamId).HasColumnName("managed_team_id");
            user.Property(u => u.Status).HasColumnName("status").HasMaxLength(16).IsRequired();
            user.Property(u => u.CreatedAt).HasColumnName("created_at");
            user.Property(u => u.UpdatedAt).HasColumnName("updated_at");

            user.HasIndex(u => u.Email).IsUnique().HasDatabaseName("ix_users_email");
            user.HasIndex(u => u.TeamId).HasDatabaseName("ix_users_team_id");
            user.HasIndex(u => new { u.Role, u.Status }).HasDatabaseName("ix_users_role_status");
            // EF indexes every foreign key by convention; this only names that index consistently.
            user.HasIndex(u => u.ManagedTeamId).HasDatabaseName("ix_users_managed_team_id");

            user.HasOne(u => u.Team).WithMany().HasForeignKey(u => u.TeamId)
                .HasConstraintName("fk_users_teams_team_id").OnDelete(DeleteBehavior.Restrict);
            user.HasOne(u => u.ManagedTeam).WithMany().HasForeignKey(u => u.ManagedTeamId)
                .HasConstraintName("fk_users_teams_managed_team_id").OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SignInThrottleRow>(throttle =>
        {
            throttle.ToTable("sign_in_throttles");
            throttle.HasKey(t => t.ThrottleKey).HasName("pk_sign_in_throttles");
            throttle.Property(t => t.ThrottleKey).HasColumnName("throttle_key").HasColumnType("char(64)");
            throttle.Property(t => t.FailureCount).HasColumnName("failure_count");
            throttle.Property(t => t.WindowStartedAt).HasColumnName("window_started_at");
            throttle.Property(t => t.LockedUntil).HasColumnName("locked_until");
        });
    }
}

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model without starting the service or needing a
/// database. The connection string is a placeholder and is never opened.
/// </summary>
public sealed class IdentityDbContextDesignTimeFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IdentityDbContext>().UseNpgsql("Host=design-time-only").Options);
}
