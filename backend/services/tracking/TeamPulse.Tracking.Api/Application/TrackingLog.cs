namespace TeamPulse.Tracking.Application;

/// <summary>
/// Event Tracking's log events (data-model.md section 6 <c>LogEvent</c>, research R16). Opaque IDs
/// only: no entry status, no activity type, no token. Next to the request's <c>callerId</c> those would
/// say what one person did (constitution Principle I, FR-036).
/// </summary>
public static partial class TrackingLog
{
    #region Constants and fields

    /// <summary>The log category of these events.</summary>
    public const string Category = "TeamPulse.Tracking";

    #endregion

    #region Public methods

    /// <summary>A log request was accepted, including a no-op (<paramref name="changed"/> false).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="activityId">The entry.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="changed">Whether the entry was created or its status changed.</param>
    [LoggerMessage(EventId = 4001, EventName = "activity_logged", Level = LogLevel.Information,
        Message = "Entry {activityId} of habit {habitId} logged (changed: {changed})")]
    public static partial void ActivityLogged(ILogger logger, Guid activityId, Guid habitId, bool changed);

    /// <summary>The Habit lookup failed, so the request answered <c>503</c> and stored nothing.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c> or <c>status_5xx</c>.</param>
    [LoggerMessage(EventId = 4002, EventName = "habit_lookup_failed", Level = LogLevel.Warning,
        Message = "Looking up habit {habitId} failed ({kind})")]
    public static partial void HabitLookupFailed(ILogger logger, Guid habitId, string kind);

    /// <summary>
    /// A streak read couldn't reach the streak store, so it answered <c>503</c>
    /// (specs/004-event-pipeline-streaks data-model.md section 9). Carries no streak value.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    [LoggerMessage(EventId = 4003, EventName = "streak_read_failed", Level = LogLevel.Warning,
        Message = "Reading streaks failed ({kind})")]
    public static partial void StreakReadFailed(ILogger logger, string kind);

    #endregion
}
