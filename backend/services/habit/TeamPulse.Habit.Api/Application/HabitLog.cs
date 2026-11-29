namespace TeamPulse.Habits.Application;

/// <summary>
/// The Habit service's audit events (data-model.md section 6 <c>LogEvent</c>, research R16). Each
/// carries the habit's opaque ID only. No entry carries a name, a description, a token, an activity
/// type, a visibility or a status: next to the request's <c>callerId</c> those would describe one
/// person's wellness (constitution Principle I, FR-036).
/// </summary>
public static partial class HabitLog
{
    #region Constants and fields

    /// <summary>The log category of the audit events.</summary>
    public const string Category = "TeamPulse.Habit";

    #endregion

    #region Public methods

    /// <summary>A member created a habit.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="habitId">The habit.</param>
    [LoggerMessage(EventId = 3001, EventName = "habit_created", Level = LogLevel.Information,
        Message = "Habit {habitId} created")]
    public static partial void HabitCreated(ILogger logger, Guid habitId);

    /// <summary>The owner edited a habit.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="habitId">The habit.</param>
    [LoggerMessage(EventId = 3002, EventName = "habit_updated", Level = LogLevel.Information,
        Message = "Habit {habitId} updated")]
    public static partial void HabitUpdated(ILogger logger, Guid habitId);

    /// <summary>The owner completed or archived a habit.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="habitId">The habit.</param>
    [LoggerMessage(EventId = 3003, EventName = "habit_status_changed", Level = LogLevel.Information,
        Message = "Habit {habitId} status changed")]
    public static partial void HabitStatusChanged(ILogger logger, Guid habitId);

    #endregion
}
