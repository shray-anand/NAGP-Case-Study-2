using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Domain.Streaks;

/// <summary>
/// Which <c>today</c> a streak read accepts (specs/004-event-pipeline-streaks data-model.md section 8
/// <c>FieldRule.today</c>, clarification Q1, FR-020). No time zone is stored, so the member's calendar
/// day comes from the app and is accepted within a day of the service's UTC date: the same tolerance
/// as the logging window.
/// </summary>
public static class StreakDay
{
    #region Constants and fields

    /// <summary>The field message for a missing, malformed or out-of-range <c>today</c>.</summary>
    public const string Message = "Send today's date from your device.";

    /// <summary>How far from the service's UTC date the member's day may be: a time zone, as <see cref="LoggingWindow.DaysAfter"/>.</summary>
    public const int Tolerance = LoggingWindow.DaysAfter;

    #endregion

    #region Public methods

    /// <summary>Whether <paramref name="today"/> can be the member's calendar day when the service's UTC date is <paramref name="utcToday"/>.</summary>
    /// <param name="today">The day the app sent.</param>
    /// <param name="utcToday">The service's UTC date.</param>
    /// <returns>True when it is within one day of <paramref name="utcToday"/>.</returns>
    public static bool Allows(DateOnly today, DateOnly utcToday) =>
        today >= utcToday.AddDays(-Tolerance) && today <= utcToday.AddDays(Tolerance);

    #endregion
}
