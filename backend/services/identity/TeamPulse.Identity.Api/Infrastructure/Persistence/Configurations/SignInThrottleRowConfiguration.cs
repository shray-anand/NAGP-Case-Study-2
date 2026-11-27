using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace TeamPulse.Identity.Infrastructure.Persistence.Configurations;

/// <summary>Maps <see cref="SignInThrottleRow"/> to the <c>sign_in_throttles</c> table (data-model.md section 3).</summary>
public sealed class SignInThrottleRowConfiguration : IEntityTypeConfiguration<SignInThrottleRow>
{
    #region Public methods

    /// <summary>Configures the table and its columns.</summary>
    /// <param name="builder">The entity builder.</param>
    public void Configure(EntityTypeBuilder<SignInThrottleRow> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("sign_in_throttles");
        builder.HasKey(t => t.ThrottleKey).HasName("pk_sign_in_throttles");
        builder.Property(t => t.ThrottleKey).HasColumnName("throttle_key").HasColumnType("char(64)");
        builder.Property(t => t.FailureCount).HasColumnName("failure_count");
        builder.Property(t => t.WindowStartedAt).HasColumnName("window_started_at");
        builder.Property(t => t.LockedUntil).HasColumnName("locked_until");
    }

    #endregion
}
