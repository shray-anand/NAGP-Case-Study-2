using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="User"/> to the <c>users</c> table (data-model.md section 2). The value objects
/// are stored as their string values, and the teams are referenced by foreign key only: the
/// aggregate holds IDs, not navigations.
/// </summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    #region Public methods

    /// <summary>Configures the table, its columns, CHECK constraints, indexes and foreign keys.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<User> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("users", table =>
        {
            table.HasCheckConstraint("ck_users_role", "role IN ('employee', 'manager', 'admin')");
            table.HasCheckConstraint("ck_users_status", "status IN ('active', 'deactivated')");
            // FR-020: a manager has exactly one managed team, and nobody else has one.
            table.HasCheckConstraint("ck_users_managed_team", "(role = 'manager') = (managed_team_id IS NOT NULL)");
        });
        builder.HasKey(u => u.Id).HasName("pk_users");
        builder.Property(u => u.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(u => u.Email).HasColumnName("email").HasMaxLength(EmailAddress.MaxLength).IsRequired()
            .HasConversion(email => email.Value, value => EmailAddress.Create(value));
        builder.Property(u => u.DisplayName).HasColumnName("display_name").HasMaxLength(User.DisplayNameMaxLength).IsRequired();
        builder.Property(u => u.PasswordHash).HasColumnName("password_hash").HasMaxLength(256).IsRequired();
        builder.Property(u => u.Role).HasColumnName("role").HasMaxLength(16).IsRequired()
            .HasConversion(role => role.Value, value => UserRole.Parse(value));
        builder.Property(u => u.TeamId).HasColumnName("team_id");
        builder.Property(u => u.ManagedTeamId).HasColumnName("managed_team_id");
        builder.Property(u => u.Status).HasColumnName("status").HasMaxLength(16).IsRequired()
            .HasConversion(status => status.Value, value => AccountStatus.Parse(value));
        builder.Property(u => u.CreatedAt).HasColumnName("created_at");
        builder.Property(u => u.UpdatedAt).HasColumnName("updated_at");
        builder.Ignore(u => u.IsActiveAdministrator);
        builder.Ignore(u => u.CanSignIn);

        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName(IndexNames.UserEmail);
        builder.HasIndex(u => u.TeamId).HasDatabaseName("ix_users_team_id");
        builder.HasIndex(u => new { u.Role, u.Status }).HasDatabaseName("ix_users_role_status");
        // EF indexes every foreign key by convention; this only names that index consistently.
        builder.HasIndex(u => u.ManagedTeamId).HasDatabaseName("ix_users_managed_team_id");

        builder.HasOne<Team>().WithMany().HasForeignKey(u => u.TeamId)
            .HasConstraintName("fk_users_teams_team_id").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Team>().WithMany().HasForeignKey(u => u.ManagedTeamId)
            .HasConstraintName("fk_users_teams_managed_team_id").OnDelete(DeleteBehavior.Restrict);
    }

    #endregion
}
