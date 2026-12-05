using System.Diagnostics;
using TeamPulse.Notification.Events;

namespace TeamPulse.Notification;

/// <summary>
/// The worker's traces (FR-022): one consumer span per handled message, continuing the envelope's
/// <c>traceparent</c> so the trace runs from the request that caused the event to the notification.
/// Tags carry opaque IDs only.
/// </summary>
public static class NotificationTelemetry
{
    #region Constants and fields

    /// <summary>The activity source's name, added to the tracer provider.</summary>
    public const string SourceName = "TeamPulse.Notification";

    /// <summary>The activity source.</summary>
    private static readonly ActivitySource Source = new(SourceName);

    #endregion

    #region Public methods

    /// <summary>Starts the consumer span for one event, or returns null when nobody listens.</summary>
    /// <param name="message">The checked event.</param>
    /// <returns>The span, or null.</returns>
    public static Activity? StartConsumer(EventMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        ActivityContext.TryParse(message.Traceparent, null, isRemote: true, out var parent);
        var activity = Source.StartActivity($"process {message.DetailType}", ActivityKind.Consumer, parent);
        activity?.SetTag("messaging.system", "aws_sqs");
        activity?.SetTag("messaging.operation.type", "process");
        activity?.SetTag("eventId", message.EventId);
        activity?.SetTag("detailType", message.DetailType);
        activity?.SetTag("correlationId", message.CorrelationId);
        return activity;
    }

    #endregion
}
