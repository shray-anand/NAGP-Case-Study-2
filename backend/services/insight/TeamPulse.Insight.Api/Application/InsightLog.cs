namespace TeamPulse.Insight.Application;

/// <summary>
/// The Insight service's log events (data-model.md section 12 <c>LogEvent</c>). Opaque IDs or a failure
/// kind only: never an activity type, a status, a date, or any count, rate or streak of a member or a
/// bucket. Next to the request's <c>callerId</c> those would describe one person (FR-032).
/// </summary>
public static partial class InsightLog
{
    #region Constants and fields

    /// <summary>The log category of these events.</summary>
    public const string Category = "TeamPulse.Insight";

    #endregion

    #region Public methods

    /// <summary>A read couldn't reach an analytics store, so it answered <c>503</c>.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="kind"><c>timeout</c>, <c>unreachable</c>, <c>missing_table</c> or <c>error</c>.</param>
    [LoggerMessage(EventId = 6001, EventName = "analytics_read_failed", Level = LogLevel.Warning,
        Message = "Reading analytics failed ({kind})")]
    public static partial void AnalyticsReadFailed(ILogger logger, string kind);

    /// <summary>A team read was answered. Who read it is the entry's caller context.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="teamId">The team.</param>
    [LoggerMessage(EventId = 6002, EventName = "team_analytics_read", Level = LogLevel.Information,
        Message = "Team {teamId} analytics read")]
    public static partial void TeamAnalyticsRead(ILogger logger, Guid teamId);

    /// <summary><see cref="Privacy.TeamAccess"/> refused a team read (<c>403</c>).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="teamId">The requested team.</param>
    [LoggerMessage(EventId = 6003, EventName = "team_analytics_refused", Level = LogLevel.Information,
        Message = "Team {teamId} analytics refused")]
    public static partial void TeamAnalyticsRefused(ILogger logger, Guid teamId);

    #endregion
}
