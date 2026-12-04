using System.Globalization;
using System.Text.RegularExpressions;
using TeamPulse.BuildingBlocks.Application;

namespace TeamPulse.Insight.Application.Validation;

/// <summary>
/// The field rules of both operations (data-model.md section 10 <c>FieldRule</c>, research R9, FR-006).
/// Query values arrive as raw strings, so a malformed value is a field error, never a binding error.
/// Every failing field gets one message, keyed by its camelCase name.
/// </summary>
public static partial class AnalyticsRangeRules
{
    #region Constants and fields

    /// <summary>The <c>today</c> message, as slices 4 to 6.</summary>
    public const string TodayMessage = "Send today's date from your device.";

    /// <summary>The <c>from</c> or <c>to</c> message when it is missing or not a date, as slice 6.</summary>
    public const string DateMessage = "Choose a valid date.";

    /// <summary>The <c>from</c> message when it is more than 365 days before <c>today</c>.</summary>
    public const string TooOldMessage = "Analytics go back 365 days.";

    /// <summary>The <c>to</c> message when it is before <c>from</c>, as slice 6.</summary>
    public const string EndBeforeStartMessage = "End on or after the start date.";

    /// <summary>The <c>to</c> message when it is after <c>today</c>.</summary>
    public const string FutureMessage = "The range can't end after today.";

    /// <summary>The <c>to</c> message when the range is longer than 90 days.</summary>
    public const string TooLongMessage = "Choose at most 90 days.";

    /// <summary>The <c>activityType</c> filter message, as slice 4.</summary>
    public const string ActivityTypeMessage = "Choose a valid filter.";

    /// <summary>How far from the service's UTC date the caller's <c>today</c> may be: one time zone's day.</summary>
    public const int TodayTolerance = 1;

    /// <summary>How many days back a range may start (FR-006).</summary>
    public const int MaxDaysBack = 365;

    /// <summary>The longest range, counting both ends (FR-006).</summary>
    public const int MaxRangeDays = 90;

    #endregion

    #region Public methods

    /// <summary>Validates a request against the service's clock.</summary>
    /// <param name="today">The raw <c>today</c>.</param>
    /// <param name="from">The raw <c>from</c>.</param>
    /// <param name="to">The raw <c>to</c>.</param>
    /// <param name="activityType">The raw <c>activityType</c>, or null.</param>
    /// <param name="clock">The service's clock, for its UTC date.</param>
    /// <param name="errors">Collects the failures.</param>
    /// <returns>The range, or null when any field failed.</returns>
    public static AnalyticsRange? Validate(string? today, string? from, string? to, string? activityType, TimeProvider clock, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(clock);
        return Validate(today, from, to, activityType, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), errors);
    }

    /// <summary>
    /// Validates a request: <c>today</c> within one day of <paramref name="utcToday"/>; <c>from</c> and
    /// <c>to</c> real dates, <c>from</c> no more than 365 days before <c>today</c>, <c>to</c> on or after
    /// <c>from</c> and no later than <c>today</c>, at most 90 days counting both ends; <c>activityType</c>
    /// absent or one of the five types. The checks against <c>today</c> need a valid <c>today</c>.
    /// </summary>
    /// <param name="today">The raw <c>today</c>.</param>
    /// <param name="from">The raw <c>from</c>.</param>
    /// <param name="to">The raw <c>to</c>.</param>
    /// <param name="activityType">The raw <c>activityType</c>, or null.</param>
    /// <param name="utcToday">The service's UTC date.</param>
    /// <param name="errors">Collects the failures.</param>
    /// <returns>The range, or null when any field failed.</returns>
    public static AnalyticsRange? Validate(string? today, string? from, string? to, string? activityType, DateOnly utcToday, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        DateOnly? day = null;
        if (TryParseDate(today, out var parsedToday)
            && parsedToday >= utcToday.AddDays(-TodayTolerance)
            && parsedToday <= utcToday.AddDays(TodayTolerance))
        {
            day = parsedToday;
        }
        else
        {
            errors.Add("today", TodayMessage);
        }

        DateOnly? start = null;
        if (!TryParseDate(from, out var parsedFrom))
        {
            errors.Add("from", DateMessage);
        }
        else if (day is { } caller && parsedFrom < caller.AddDays(-MaxDaysBack))
        {
            errors.Add("from", TooOldMessage);
        }
        else
        {
            start = parsedFrom;
        }

        DateOnly? end = null;
        if (!TryParseDate(to, out var parsedTo))
        {
            errors.Add("to", DateMessage);
        }
        else if (start is { } first && parsedTo < first)
        {
            errors.Add("to", EndBeforeStartMessage);
        }
        else if (day is { } caller && parsedTo > caller)
        {
            errors.Add("to", FutureMessage);
        }
        else if (start is { } begin && parsedTo.DayNumber - begin.DayNumber + 1 > MaxRangeDays)
        {
            errors.Add("to", TooLongMessage);
        }
        else
        {
            end = parsedTo;
        }

        string? type = null;
        if (!string.IsNullOrEmpty(activityType))
        {
            if (ActivityTypes.IsKnown(activityType))
            {
                type = activityType;
            }
            else
            {
                errors.Add("activityType", ActivityTypeMessage);
            }
        }

        return errors.HasErrors || day is null || start is null || end is null ? null : new AnalyticsRange(day.Value, start.Value, end.Value, type);
    }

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

    /// <summary>The shape of a <c>YYYY-MM-DD</c> date, checked before parsing so <c>2026-1-5</c> fails.</summary>
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatePattern();

    #endregion
}
