using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Persistence;

/// <summary>
/// Operational database startup events. They are not catalog events: their PascalCase names are
/// never written as <c>eventName</c>, so metric filters don't count them.
/// </summary>
public static partial class PersistenceLog
{
    #region Constants and fields

    /// <summary>The log category of these events.</summary>
    public const string Category = "TeamPulse.Persistence";

    #endregion

    #region Public methods

    /// <summary>The database refused a connection during startup; the initializer retries.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exceptionType">The exception type only: its message can name the host or the user.</param>
    [LoggerMessage(EventId = 1101, EventName = "DatabaseUnavailable", Level = LogLevel.Warning,
        Message = "The database is not reachable yet ({exceptionType}); retrying")]
    public static partial void DatabaseUnavailable(ILogger logger, string exceptionType);

    /// <summary>Pending migrations, if any, were applied.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="context">The <c>DbContext</c> type name.</param>
    [LoggerMessage(EventId = 1102, EventName = "DatabaseMigrated", Level = LogLevel.Information,
        Message = "Migrated the database of {context}")]
    public static partial void DatabaseMigrated(ILogger logger, string context);

    #endregion
}
