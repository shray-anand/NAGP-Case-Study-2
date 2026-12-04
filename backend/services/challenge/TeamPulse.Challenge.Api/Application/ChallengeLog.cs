namespace TeamPulse.Challenges.Application;

/// <summary>
/// The Challenge service's log events (data-model.md section 16 <c>LogEvent</c>). Opaque IDs, a reason
/// or a failure kind only: never a challenge's name or description, an activity type, or a progress
/// figure. Next to the request's <c>callerId</c> those would describe one person (constitution
/// Principle I, FR-032).
/// </summary>
public static partial class ChallengeLog
{
    #region Constants and fields

    /// <summary>The log category of these events.</summary>
    public const string Category = "TeamPulse.Challenge";

    /// <summary>The <c>challenge_join_refused.reason</c> after the last day to join.</summary>
    public const string ReasonClosed = "closed";

    /// <summary>The <c>challenge_join_refused.reason</c> for an unknown or deleted challenge.</summary>
    public const string ReasonNotFound = "not_found";

    #endregion

    #region Public methods

    /// <summary>An administrator created a challenge.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="challengeId">The challenge.</param>
    [LoggerMessage(EventId = 5001, EventName = "challenge_created", Level = LogLevel.Information,
        Message = "Challenge {challengeId} created")]
    public static partial void ChallengeCreated(ILogger logger, Guid challengeId);

    /// <summary>An administrator deleted a challenge nobody had joined.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="challengeId">The challenge.</param>
    [LoggerMessage(EventId = 5002, EventName = "challenge_deleted", Level = LogLevel.Information,
        Message = "Challenge {challengeId} deleted")]
    public static partial void ChallengeDeleted(ILogger logger, Guid challengeId);

    /// <summary>A delete was refused because somebody had joined (<c>409</c>).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="challengeId">The challenge.</param>
    [LoggerMessage(EventId = 5003, EventName = "challenge_delete_refused", Level = LogLevel.Information,
        Message = "Deleting challenge {challengeId} refused: it has participants")]
    public static partial void ChallengeDeleteRefused(ILogger logger, Guid challengeId);

    /// <summary>A member joined a challenge: a new enrollment.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="enrollmentId">The new enrollment.</param>
    [LoggerMessage(EventId = 5004, EventName = "challenge_joined", Level = LogLevel.Information,
        Message = "Challenge {challengeId} joined (enrollment {enrollmentId})")]
    public static partial void ChallengeJoined(ILogger logger, Guid challengeId, Guid enrollmentId);

    /// <summary>A join was refused: <c>409</c> after the last day to join, or <c>404</c>.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="reason"><see cref="ReasonClosed"/> or <see cref="ReasonNotFound"/>.</param>
    [LoggerMessage(EventId = 5005, EventName = "challenge_join_refused", Level = LogLevel.Information,
        Message = "Joining challenge {challengeId} refused ({reason})")]
    public static partial void ChallengeJoinRefused(ILogger logger, Guid challengeId, string reason);

    /// <summary>
    /// A progress, leaderboard or badge read couldn't reach the progress store, so it answered
    /// <c>503</c>. Carries no progress value.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    [LoggerMessage(EventId = 5006, EventName = "progress_read_failed", Level = LogLevel.Warning,
        Message = "Reading progress failed ({kind})")]
    public static partial void ProgressReadFailed(ILogger logger, string kind);

    #endregion
}
