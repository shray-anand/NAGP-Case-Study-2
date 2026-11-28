using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TeamPulse.BuildingBlocks.Contracts;
using TeamPulse.BuildingBlocks.Correlation;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// The EF Core <see cref="IOutbox"/>. It builds the envelope at recording time, while the request's
/// correlation ID and trace still exist, because the publisher later runs outside the request
/// (FR-027, research R3).
/// </summary>
public sealed class Outbox : IOutbox
{
    #region Constants and fields

    /// <summary>The web defaults: camelCase names, nulls written inside <c>data</c>.</summary>
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>The service's scoped context, shared with its unit of work.</summary>
    private readonly DbContext _db;

    /// <summary>The service's clock, for <c>occurredAt</c>.</summary>
    private readonly TimeProvider _time;

    #endregion

    #region Constructors

    /// <summary>Creates the outbox.</summary>
    /// <param name="db">The service's scoped context, shared with its unit of work.</param>
    /// <param name="time">The service's clock, for <c>occurredAt</c>.</param>
    public Outbox(DbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public OutboxMessage Add(string detailType, int schemaVersion, object data)
    {
        ArgumentException.ThrowIfNullOrEmpty(detailType);
        ArgumentNullException.ThrowIfNull(data);
        var occurredAt = _time.GetUtcNowToMicroseconds();
        var envelope = new EventEnvelope<object>(
            Guid.CreateVersion7(occurredAt),
            schemaVersion,
            occurredAt,
            CorrelationId.Current ?? CorrelationId.NewId(),
            Traceparent(Activity.Current),
            data);
        var detail = JsonSerializer.Serialize(envelope, SerializerOptions);
        var message = OutboxMessage.Create(envelope.EventId, detailType, detail, occurredAt);
        _db.Set<OutboxMessage>().Add(message);
        return message;
    }

    /// <summary>The W3C <c>traceparent</c> of <paramref name="activity"/>, or null without a trace.</summary>
    /// <param name="activity">The current activity, if any.</param>
    /// <returns><c>00-&lt;trace id&gt;-&lt;span id&gt;-&lt;flags&gt;</c>, or null.</returns>
    public static string? Traceparent(Activity? activity)
    {
        if (activity is null || activity.TraceId == default || activity.SpanId == default)
        {
            return null;
        }

        var flags = (activity.ActivityTraceFlags & ActivityTraceFlags.Recorded) != 0 ? "01" : "00";
        return $"00-{activity.TraceId.ToHexString()}-{activity.SpanId.ToHexString()}-{flags}";
    }

    #endregion
}
