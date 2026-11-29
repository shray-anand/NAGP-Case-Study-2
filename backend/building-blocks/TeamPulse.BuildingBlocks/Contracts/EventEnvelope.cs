using System.Text.Json.Serialization;

namespace TeamPulse.BuildingBlocks.Contracts;

/// <summary>
/// The EventBridge <c>detail</c> of every TeamPulse event (system design section 4.3, D17;
/// <c>contracts/events/envelope.schema.json</c>). Serialised with the web defaults: camelCase,
/// nulls inside <see cref="Data"/> written, and <see cref="Traceparent"/> left out when there was no
/// trace. <see cref="Data"/> belongs to the publishing service and carries identifiers and
/// categorical fields only (constitution Principle I).
/// </summary>
/// <typeparam name="TData">The event-specific payload type.</typeparam>
/// <param name="EventId">Unique per event, a UUIDv7. Consumers record it to stay idempotent.</param>
/// <param name="SchemaVersion">The version of the event's <c>data</c> schema, from 1.</param>
/// <param name="OccurredAt">When the change was recorded, in UTC.</param>
/// <param name="CorrelationId">The correlation ID of the request that caused the event.</param>
/// <param name="Traceparent">The W3C trace context of the recording span, or null without a trace.</param>
/// <param name="Data">The event-specific payload.</param>
public sealed record EventEnvelope<TData>(
    Guid EventId,
    int SchemaVersion,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Traceparent,
    TData Data);
