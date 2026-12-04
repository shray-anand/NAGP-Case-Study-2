namespace TeamPulse.Notification;

/// <summary>
/// The Notification worker's operational log events (data-model.md section 13 <c>LogEvent</c>),
/// written to stdout and OTLP like every service's. Opaque IDs, outcomes and failure kinds only:
/// never an entry's <c>details</c>, an activity type, a date of a person's activity, a streak value
/// or a percent (FR-024). Notification entries themselves go to the sink, never here.
/// </summary>
public static partial class NotificationLog
{
    #region Constants and fields

    /// <summary>The log category of these events.</summary>
    public const string Category = "TeamPulse.Notification";

    #endregion

    #region Public methods

    /// <summary>A message was handled and deleted from the queue.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventId">The envelope's <c>eventId</c>.</param>
    /// <param name="detailType">The event's <c>detail-type</c>.</param>
    /// <param name="correlationId">The envelope's <c>correlationId</c>.</param>
    /// <param name="outcome"><c>applied</c>, <c>unchanged</c>, <c>duplicate</c> or <c>stale</c>.</param>
    /// <param name="durationMs">How long handling took.</param>
    [LoggerMessage(EventId = 6001, EventName = "event_processed", Level = LogLevel.Information,
        Message = "Event {eventId} ({detailType}) processed: {outcome} in {durationMs} ms (correlation {correlationId})")]
    public static partial void EventProcessed(ILogger logger, Guid eventId, string detailType, string correlationId, string outcome, long durationMs);

    /// <summary>A message failed a never-retry check and was moved to the dead-letter queue.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="detailType">The event's <c>detail-type</c>, when readable.</param>
    /// <param name="correlationId">The envelope's <c>correlationId</c>, when readable.</param>
    /// <param name="errorMessage">The check and the path that failed, never a value.</param>
    [LoggerMessage(EventId = 6002, EventName = "event_rejected", Level = LogLevel.Warning,
        Message = "Event ({detailType}) rejected: {errorMessage} (correlation {correlationId})")]
    public static partial void EventRejected(ILogger logger, string? detailType, string? correlationId, string errorMessage);

    /// <summary>Handling failed in a way a retry may fix; the message stays on the queue.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventId">The envelope's <c>eventId</c>.</param>
    /// <param name="detailType">The event's <c>detail-type</c>.</param>
    /// <param name="correlationId">The envelope's <c>correlationId</c>.</param>
    /// <param name="receiveCount">How many times the queue has delivered the message.</param>
    /// <param name="retryInSeconds">The visibility the message was given before its next receive.</param>
    /// <param name="errorKind"><c>store_unavailable</c>, <c>sink_failed</c>, <c>claim_held</c> or <c>unexpected</c>.</param>
    [LoggerMessage(EventId = 6003, EventName = "event_processing_failed", Level = LogLevel.Warning,
        Message = "Event {eventId} ({detailType}) failed ({errorKind}), receive {receiveCount}, retry in {retryInSeconds} s (correlation {correlationId})")]
    public static partial void EventProcessingFailed(
        ILogger logger, Guid eventId, string detailType, string correlationId, int receiveCount, int retryInSeconds, string errorKind);

    /// <summary>One notification entry was written and its claim confirmed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="notificationId">The entry's identity.</param>
    /// <param name="kind">The entry's kind.</param>
    /// <param name="eventId">The causing event.</param>
    /// <param name="correlationId">The causing event's correlation ID.</param>
    [LoggerMessage(EventId = 6004, EventName = "notification_delivered", Level = LogLevel.Information,
        Message = "Notification {notificationId} ({kind}) delivered for event {eventId} (correlation {correlationId})")]
    public static partial void NotificationDelivered(ILogger logger, string notificationId, string kind, Guid eventId, string correlationId);

    /// <summary>
    /// A confirm found another claim token: the entry was written, but another copy may write it again
    /// (research R7, the accepted duplicate).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="notificationId">The entry's identity.</param>
    /// <param name="kind">The entry's kind.</param>
    [LoggerMessage(EventId = 6005, EventName = "delivery_claim_lost", Level = LogLevel.Warning,
        Message = "Delivery claim for {notificationId} ({kind}) lost before it was confirmed")]
    public static partial void DeliveryClaimLost(ILogger logger, string notificationId, string kind);

    /// <summary>A reminder run finished. Counts only.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="day">The run's day (the schedule's date, not a person's activity).</param>
    /// <param name="members">Members with at least one open habit.</param>
    /// <param name="reminded">Reminders delivered by this run.</param>
    /// <param name="alreadyReminded">Reminders an earlier copy had already delivered.</param>
    /// <param name="durationMs">How long the run took.</param>
    /// <param name="correlationId">The <c>ReminderDue</c> event's correlation ID.</param>
    [LoggerMessage(EventId = 6006, EventName = "reminder_run_completed", Level = LogLevel.Information,
        Message = "Reminder run for {day}: {members} members, {reminded} reminded, {alreadyReminded} already reminded, {durationMs} ms (correlation {correlationId})")]
    public static partial void ReminderRunCompleted(
        ILogger logger, string day, int members, int reminded, int alreadyReminded, long durationMs, string correlationId);

    /// <summary>Receiving from the queue failed; the consumer waits and tries again.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="errorKind">The failure's kind.</param>
    [LoggerMessage(EventId = 6007, EventName = "queue_receive_failed", Level = LogLevel.Warning,
        Message = "Receiving from the notification queue failed ({errorKind})")]
    public static partial void QueueReceiveFailed(ILogger logger, string errorKind);

    /// <summary>Moving a rejected message to the dead-letter queue failed; redrive will move it later.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventId">The envelope's <c>eventId</c>, when readable.</param>
    /// <param name="errorKind">The failure's kind.</param>
    [LoggerMessage(EventId = 6008, EventName = "dead_letter_send_failed", Level = LogLevel.Warning,
        Message = "Sending event {eventId} to the dead-letter queue failed ({errorKind})")]
    public static partial void DeadLetterSendFailed(ILogger logger, Guid? eventId, string errorKind);

    #endregion
}
