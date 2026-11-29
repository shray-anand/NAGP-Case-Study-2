namespace TeamPulse.Tracking.Domain.Entries;

/// <summary>
/// Which days the service accepts (research R12). No time zone is stored, so the window is tolerant:
/// every time zone's "today" is within a day of UTC, so the service accepts from 8 days before to 1 day
/// after its own UTC date, and not before the UTC date of the habit's creation minus 1. The app offers
/// exactly today and the 7 days before from the device's local date (FR-015).
/// </summary>
public static class LoggingWindow
{
    #region Constants and fields

    /// <summary>The field message for a day outside the window.</summary>
    public const string Message = "You can log today and the previous 7 days, from the day the habit was created.";

    /// <summary>How far before the UTC date a day may be: 7 days plus a time zone.</summary>
    public const int DaysBefore = 8;

    /// <summary>How far after the UTC date a day may be: a time zone.</summary>
    public const int DaysAfter = 1;

    #endregion

    #region Public methods

    /// <summary>Whether <paramref name="activityDate"/> can be logged for a habit created at <paramref name="habitCreatedAt"/>.</summary>
    /// <param name="activityDate">The member's calendar day.</param>
    /// <param name="habitCreatedAt">When the habit was created.</param>
    /// <param name="utcToday">The service's UTC date.</param>
    /// <returns>True when the day is inside the window.</returns>
    public static bool Allows(DateOnly activityDate, DateTimeOffset habitCreatedAt, DateOnly utcToday)
    {
        var earliestForHabit = DateOnly.FromDateTime(habitCreatedAt.UtcDateTime).AddDays(-1);
        return activityDate <= utcToday.AddDays(DaysAfter)
            && activityDate >= utcToday.AddDays(-DaysBefore)
            && activityDate >= earliestForHabit;
    }

    #endregion
}
