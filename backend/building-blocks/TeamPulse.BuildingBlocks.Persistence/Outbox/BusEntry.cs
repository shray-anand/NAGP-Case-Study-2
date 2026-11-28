namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>One <c>PutEvents</c> entry, built from an <see cref="OutboxMessage"/> (research R4).</summary>
/// <param name="Source">The EventBridge <c>Source</c>: <c>teampulse.&lt;service&gt;</c>.</param>
/// <param name="DetailType">The EventBridge <c>DetailType</c>.</param>
/// <param name="Detail">The stored envelope JSON, verbatim.</param>
/// <param name="EventBusName">The bus, from <c>Events__BusName</c>.</param>
/// <param name="Time">The envelope's <c>occurredAt</c>.</param>
public sealed record BusEntry(string Source, string DetailType, string Detail, string EventBusName, DateTimeOffset Time);
