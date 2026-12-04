namespace TeamPulse.Notification.Events;

/// <summary>
/// One accepted queue message: the EventBridge fields the worker routes by, the checked envelope and
/// its typed <c>data</c> (contracts/notification-delivery.md, "Accepted messages").
/// </summary>
/// <param name="Source">The event's <c>source</c>, for example <c>teampulse.habit</c>.</param>
/// <param name="DetailType">The event's <c>detail-type</c>, for example <c>HabitCreated</c>.</param>
/// <param name="EventId">The envelope's <c>eventId</c>.</param>
/// <param name="SchemaVersion">The envelope's <c>schemaVersion</c>.</param>
/// <param name="OccurredAt">The envelope's <c>occurredAt</c>.</param>
/// <param name="CorrelationId">The envelope's <c>correlationId</c>.</param>
/// <param name="Traceparent">The envelope's <c>traceparent</c>, or null without a trace.</param>
/// <param name="Data">The typed <c>data</c>, one of the <c>*Data</c> records in this folder.</param>
public sealed record EventMessage(
    string Source,
    string DetailType,
    Guid EventId,
    int SchemaVersion,
    DateTimeOffset OccurredAt,
    string CorrelationId,
    string? Traceparent,
    object Data)
{
    #region Properties

    /// <summary>The trace ID from <see cref="Traceparent"/> (its second field), or null without a trace.</summary>
    public string? TraceId => Traceparent is { Length: 55 } traceparent ? traceparent[3..35] : null;

    /// <summary>The UTC date of <see cref="OccurredAt"/>, the <c>about</c> of most notifications (data-model.md section 8).</summary>
    public DateOnly OccurredOn => DateOnly.FromDateTime(OccurredAt.UtcDateTime);

    #endregion

    #region Public methods

    /// <summary>The typed <c>data</c>, for a handler that knows its event.</summary>
    /// <typeparam name="T">The data record, for example <see cref="HabitCreatedData"/>.</typeparam>
    /// <returns>The data.</returns>
    /// <exception cref="InvalidOperationException">The message carries another event's data.</exception>
    public T DataAs<T>()
        where T : class =>
        Data as T ?? throw new InvalidOperationException($"{DetailType} carries {Data.GetType().Name}, not {typeof(T).Name}.");

    #endregion
}
