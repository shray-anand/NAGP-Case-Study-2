using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TeamPulse.Identity.Domain.Teams;

namespace TeamPulse.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="Team"/> to the <c>teams</c> table (data-model.md section 1).</summary>
public sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    #region Public methods

    /// <summary>Configures the table, its columns and the unique name index.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<Team> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("teams");
        builder.HasKey(t => t.Id).HasName("pk_teams");
        builder.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(t => t.Name).HasColumnName("name").HasMaxLength(Team.NameMaxLength).IsRequired();
        builder.Property(t => t.NormalizedName).HasColumnName("normalized_name").HasMaxLength(Team.NameMaxLength).IsRequired();
        builder.Property(t => t.CreatedAt).HasColumnName("created_at");
        builder.HasIndex(t => t.NormalizedName).IsUnique().HasDatabaseName(IndexNames.TeamNormalizedName);
    }

    #endregion
}
