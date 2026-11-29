namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// Records integration events in the service's own transaction (FR-022, research R3). The service's
/// unit of work calls it for each domain event, then saves once, so the change and its events
/// commit together.
/// </summary>
public interface IOutbox
{
    #region Public methods

    /// <summary>
    /// Builds the envelope for <paramref name="data"/> and adds its <see cref="OutboxMessage"/> to the
    /// scoped context. Nothing is written until the unit of work saves.
    /// </summary>
    /// <param name="detailType">The EventBridge <c>DetailType</c>, for example <c>HabitCreated</c>.</param>
    /// <param name="schemaVersion">The version of the event's <c>data</c> schema.</param>
    /// <param name="data">The event's payload record; identifiers and categorical fields only.</param>
    /// <returns>The added message.</returns>
    OutboxMessage Add(string detailType, int schemaVersion, object data);

    #endregion
}
