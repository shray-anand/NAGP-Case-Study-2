using Microsoft.EntityFrameworkCore;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// Maps <see cref="OutboxMessage"/> into a service's own <c>DbContext</c>, so the outbox shares the
/// service's database, credentials and transactions (research R3, D20). Migrations create the table
/// like any other.
/// </summary>
public static class OutboxModelBuilderExtensions
{
    #region Constants and fields

    /// <summary>The table name, the same in every publishing database.</summary>
    public const string TableName = "outbox_messages";

    /// <summary>The partial index the publisher's query uses.</summary>
    public const string UnpublishedIndexName = "ix_outbox_messages_unpublished";

    #endregion

    #region Public methods

    /// <summary>
    /// Maps the <c>outbox_messages</c> table with snake_case columns and the partial index on
    /// <c>(next_attempt_at, id) WHERE published_at IS NULL</c> (data-model.md section 3).
    /// </summary>
    /// <param name="modelBuilder">The service's model builder.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static ModelBuilder AddTeamPulseOutbox(this ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.Entity<OutboxMessage>(builder =>
        {
            builder.ToTable(TableName);
            builder.HasKey(m => m.Id).HasName("pk_outbox_messages");
            builder.Property(m => m.Id).HasColumnName("id").ValueGeneratedNever();
            builder.Property(m => m.DetailType).HasColumnName("detail_type").HasMaxLength(OutboxMessage.DetailTypeMaxLength).IsRequired();
            builder.Property(m => m.Detail).HasColumnName("detail").HasColumnType("text").IsRequired();
            builder.Property(m => m.OccurredAt).HasColumnName("occurred_at");
            builder.Property(m => m.PublishedAt).HasColumnName("published_at");
            builder.Property(m => m.Attempts).HasColumnName("attempts");
            builder.Property(m => m.NextAttemptAt).HasColumnName("next_attempt_at");
            builder.Property(m => m.LastError).HasColumnName("last_error").HasMaxLength(OutboxMessage.LastErrorMaxLength);
            builder.Property(m => m.LeaseId).HasColumnName("lease_id");
            builder.Property(m => m.LeasedUntil).HasColumnName("leased_until");
            builder.HasIndex(m => new { m.NextAttemptAt, m.Id })
                .HasDatabaseName(UnpublishedIndexName)
                .HasFilter("published_at IS NULL");
        });
        return modelBuilder;
    }

    #endregion
}
