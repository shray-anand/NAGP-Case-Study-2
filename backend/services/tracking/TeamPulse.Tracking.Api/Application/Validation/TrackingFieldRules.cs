using System.Globalization;
using System.Text.RegularExpressions;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Application.Validation;

/// <summary>
/// The Tracking field rules of data-model.md section 8. Each takes the raw value, adds an error keyed
/// by the camelCase request field when it fails, and returns the cleaned value. Dates and query values
/// arrive as raw strings, so a malformed value is a field error, never a binding error.
/// </summary>
public static partial class TrackingFieldRules
{
    #region Constants and fields

    /// <summary>The log-entry <c>status</c> message.</summary>
    public const string StatusMessage = "Choose done or missed.";

    /// <summary>The list-filter message for <c>status</c>, <c>activityType</c> and <c>habitId</c>.</summary>
    public const string FilterMessage = "Choose a valid filter.";

    /// <summary>The <c>from</c> and <c>to</c> message.</summary>
    public const string RangeMessage = "Choose a date range of up to one year.";

    /// <summary>The <c>page</c> and <c>pageSize</c> message, as slice 3.</summary>
    public const string OutOfRangeMessage = "Out of range.";

    /// <summary>How many days before today <c>from</c> defaults to: the last 30 days, today included.</summary>
    public const int DefaultRangeDaysBefore = 29;

    /// <summary>The longest range: <c>to</c> at most 365 days after <c>from</c>, 366 days counting both ends.</summary>
    public const int MaxRangeDays = 365;

    /// <summary>The page size when <c>pageSize</c> is missing.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest <c>pageSize</c>.</summary>
    public const int MaxPageSize = 100;

    #endregion

    #region Public methods

    /// <summary>The log body's <c>status</c>: done or missed.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The status, or null.</returns>
    public static EntryStatus? Status(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!EntryStatus.TryParse(value, out var status))
        {
            errors.Add("status", StatusMessage);
        }

        return status;
    }

    /// <summary>
    /// The path's <c>activityDate</c>: <c>YYYY-MM-DD</c> and a real date. Whether it is inside the window
    /// is checked once the habit is known (<see cref="LoggingWindow"/>).
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? ActivityDate(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!TryParseDate(value, out var date))
        {
            errors.Add("activityDate", LoggingWindow.Message);
            return null;
        }

        return date;
    }

    /// <summary>The <c>habitId</c> list filter: optional, a UUID when given.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The habit, or null when absent or invalid.</returns>
    public static Guid? HabitIdFilter(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (!Guid.TryParseExact(value, "D", out var id))
        {
            errors.Add("habitId", FilterMessage);
            return null;
        }

        return id;
    }

    /// <summary>The <c>activityType</c> list filter: optional, a type when given.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The type, or null when absent or invalid.</returns>
    public static ActivityType? ActivityTypeFilter(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (!ActivityType.TryParse(value, out var type))
        {
            errors.Add("activityType", FilterMessage);
        }

        return type;
    }

    /// <summary>The <c>status</c> list filter: optional, done or missed when given.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The status, or null when absent or invalid.</returns>
    public static EntryStatus? StatusFilter(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (!EntryStatus.TryParse(value, out var status))
        {
            errors.Add("status", FilterMessage);
        }

        return status;
    }

    /// <summary>
    /// <c>from</c> and <c>to</c>: <c>YYYY-MM-DD</c>, defaulting to <c>utcToday − 29</c> and
    /// <c>utcToday + 1</c>; <c>to</c> not before <c>from</c>, and at most 365 days after it.
    /// </summary>
    /// <param name="from">The raw <c>from</c>.</param>
    /// <param name="to">The raw <c>to</c>.</param>
    /// <param name="utcToday">The service's UTC date.</param>
    /// <param name="errors">Collects the failures.</param>
    /// <returns>The range; meaningful only when no error was added.</returns>
    public static (DateOnly From, DateOnly To) Range(string? from, string? to, DateOnly utcToday, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var start = utcToday.AddDays(-DefaultRangeDaysBefore);
        var end = utcToday.AddDays(1);
        if (!string.IsNullOrEmpty(from) && !TryParseDate(from, out start))
        {
            errors.Add("from", RangeMessage);
        }

        if (!string.IsNullOrEmpty(to) && !TryParseDate(to, out end))
        {
            errors.Add("to", RangeMessage);
        }

        if (!errors.HasErrors && (end < start || end.DayNumber - start.DayNumber > MaxRangeDays))
        {
            errors.Add("to", RangeMessage);
        }

        return (start, end);
    }

    /// <summary>
    /// A streak read's <c>today</c>: required, <c>YYYY-MM-DD</c>, a real date, and within a day of the
    /// service's UTC date (specs/004-event-pipeline-streaks data-model.md section 8, <see cref="StreakDay"/>).
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <param name="utcToday">The service's UTC date.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The member's day, or null.</returns>
    public static DateOnly? Today(string? value, DateOnly utcToday, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!TryParseDate(value, out var today) || !StreakDay.Allows(today, utcToday))
        {
            errors.Add("today", StreakDay.Message);
            return null;
        }

        return today;
    }

    /// <summary><c>page</c> (1 or more, default 1) and <c>pageSize</c> (1 to 100, default 20), as slice 3.</summary>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="errors">Collects the failures.</param>
    /// <returns>The page request; meaningful only when no error was added.</returns>
    public static PageRequest Paging(string? page, string? pageSize, FieldErrors errors) =>
        new(Integer(page, "page", 1, int.MaxValue, 1, errors), Integer(pageSize, "pageSize", 1, MaxPageSize, DefaultPageSize, errors));

    #endregion

    #region Private methods

    /// <summary>A real calendar date written exactly as <c>YYYY-MM-DD</c>.</summary>
    private static bool TryParseDate(string? value, out DateOnly date)
    {
        date = default;
        return value is not null
            && DatePattern().IsMatch(value)
            && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    /// <summary>An optional integer within a range; the fallback when missing or invalid.</summary>
    private static int Integer(string? value, string field, int min, int max, int fallback, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value))
        {
            return fallback;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number < min || number > max)
        {
            errors.Add(field, OutOfRangeMessage);
            return fallback;
        }

        return number;
    }

    /// <summary>The shape of a <c>YYYY-MM-DD</c> date, checked before parsing so <c>2026-1-5</c> fails.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    #endregion
}
