using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// The outbox publisher's log events (specs/003-habits-activity-logging data-model.md section 6
/// <c>LogEvent</c>, research R16). They carry IDs, detail types and error codes only, never the
/// envelope or its <c>data</c> (FR-036). A failed call logs one Warning per batch, not one per row.
/// </summary>
public static partial class OutboxLog
{
    #region Constants and fields

    /// <summary>The log category of these events.</summary>
    public const string Category = "TeamPulse.Outbox";

    #endregion

    #region Public methods

    /// <summary>The bus accepted an entry.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventId">The envelope's <c>eventId</c>.</param>
    /// <param name="detailType">The event's detail type.</param>
    /// <param name="correlationId">The envelope's correlation ID.</param>
    [LoggerMessage(EventId = 1201, EventName = "event_published", Level = LogLevel.Debug,
        Message = "Published {detailType} event {eventId} ({correlationId})")]
    public static partial void EventPublished(ILogger logger, Guid eventId, string detailType, string correlationId);

    /// <summary>The bus refused one entry; the publisher retries it after the backoff.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="eventId">The envelope's <c>eventId</c>.</param>
    /// <param name="detailType">The event's detail type.</param>
    /// <param name="errorCode">The bus's error code.</param>
    /// <param name="attempts">Failed attempts so far, including this one.</param>
    [LoggerMessage(EventId = 1202, EventName = "event_publish_failed", Level = LogLevel.Warning,
        Message = "Publishing {detailType} event {eventId} failed with {errorCode} after {attempts} attempt(s)")]
    public static partial void EventPublishFailed(ILogger logger, Guid eventId, string detailType, string errorCode, int attempts);

    /// <summary>A whole <c>PutEvents</c> call failed (bus down, timeout); every row in the batch is retried.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="batchSize">The rows in the batch.</param>
    /// <param name="detailType">The batch's distinct detail types, comma-separated.</param>
    /// <param name="errorCode">Always <c>call_failed</c>.</param>
    /// <param name="attempts">The highest attempt count in the batch, including this one.</param>
    // The same catalog event as EventPublishFailed (data-model.md section 6), with batchSize in
    // place of eventId, so one metric filter counts both.
#pragma warning disable SYSLIB1025
    [LoggerMessage(EventId = 1203, EventName = "event_publish_failed", Level = LogLevel.Warning,
        Message = "Publishing a batch of {batchSize} {detailType} event(s) failed with {errorCode} after up to {attempts} attempt(s)")]
    public static partial void BatchPublishFailed(ILogger logger, int batchSize, string detailType, string errorCode, int attempts);
#pragma warning restore SYSLIB1025

    /// <summary>
    /// The publisher's loop failed outside a call, for example because the database is unreachable;
    /// it tries again after the poll interval. Not a catalog event, so its name is PascalCase.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exceptionType">The exception type only: its message can name the host or the user.</param>
    [LoggerMessage(EventId = 1204, EventName = "OutboxPublisherFailed", Level = LogLevel.Warning,
        Message = "The outbox publisher failed ({exceptionType}); retrying after the poll interval")]
    public static partial void PublisherFailed(ILogger logger, string exceptionType);

    #endregion
}
