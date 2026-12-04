using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Application.Validation;

/// <summary>
/// The Challenge field rules of data-model.md section 13 <c>FieldRule</c>. Each takes the raw value, adds
/// an error keyed by the camelCase request field when it fails, and returns the cleaned value or domain
/// value object. Dates and query values arrive as raw strings, so a malformed value is a field error,
/// never a binding error. The domain repeats the date and target rules as a backstop.
/// </summary>
public static partial class ChallengeFieldRules
{
    #region Constants and fields

    /// <summary>The <c>today</c> message, as slice 5.</summary>
    public const string TodayMessage = "Send today's date from your device.";

    /// <summary>The <c>name</c> message.</summary>
    public const string NameMessage = "Enter a name of up to 80 characters.";

    /// <summary>The <c>description</c> message.</summary>
    public const string DescriptionMessage = "Keep the description to 500 characters.";

    /// <summary>The create <c>activityType</c> message, as slice 4.</summary>
    public const string ActivityTypeMessage = "Choose an activity type.";

    /// <summary>The list-filter message for <c>activityType</c> and <c>joined</c>, as slice 4.</summary>
    public const string FilterMessage = "Choose a valid filter.";

    /// <summary>The <c>startDate</c> message when it is missing or not a date.</summary>
    public const string StartDateMissingMessage = "Choose a start date.";

    /// <summary>The <c>startDate</c> message when it is before <c>today</c>.</summary>
    public const string StartDateMessage = "The challenge can't start in the past.";

    /// <summary>The <c>endDate</c> message when it is missing or not a date.</summary>
    public const string EndDateMissingMessage = "Choose an end date.";

    /// <summary>The <c>endDate</c> message when it is before the start, and the <c>to</c> message when it is before <c>from</c>.</summary>
    public const string EndBeforeStartMessage = "End on or after the start date.";

    /// <summary>The <c>endDate</c> message when the challenge is longer than 90 days.</summary>
    public const string TooLongMessage = "A challenge can last at most 90 days.";

    /// <summary>The <c>status</c> message.</summary>
    public const string StatusMessage = "Unknown status.";

    /// <summary>The <c>from</c> and <c>to</c> message when one isn't a date.</summary>
    public const string DateMessage = "Choose a valid date.";

    /// <summary>The <c>page</c> and <c>pageSize</c> message, as slice 3.</summary>
    public const string OutOfRangeMessage = "Out of range.";

    /// <summary>How far from the service's UTC date the caller's <c>today</c> may be: one time zone's day, as slice 5.</summary>
    public const int TodayTolerance = 1;

    /// <summary>The page size when <c>pageSize</c> is missing.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest <c>pageSize</c>.</summary>
    public const int MaxPageSize = 100;

    #endregion

    #region Public methods

    /// <summary>
    /// <c>today</c>: required, <c>YYYY-MM-DD</c>, a real date, from <paramref name="utcToday"/> − 1 to
    /// <paramref name="utcToday"/> + 1 (research R3), so every time zone's today fits.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <param name="utcToday">The service's UTC date.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The caller's day, or null.</returns>
    public static DateOnly? Today(string? value, DateOnly utcToday, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!TryParseDate(value, out var today)
            || today < utcToday.AddDays(-TodayTolerance)
            || today > utcToday.AddDays(TodayTolerance))
        {
            errors.Add("today", TodayMessage);
            return null;
        }

        return today;
    }

    /// <summary>A required name: 1 to 80 characters after trimming.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The name, or null.</returns>
    public static ChallengeName? Name(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!ChallengeName.TryCreate(value, out var name))
        {
            errors.Add("name", NameMessage);
        }

        return name;
    }

    /// <summary>An optional description: up to 500 characters after trimming; empty means none.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The description, or null for none or on failure.</returns>
    public static ChallengeDescription? Description(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!ChallengeDescription.TryCreate(value, out var description))
        {
            errors.Add("description", DescriptionMessage);
        }

        return description;
    }

    /// <summary>Create: a required activity type from the fixed list.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The type, or null.</returns>
    public static ActivityType? ActivityType(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!Domain.Challenges.ActivityType.TryParse(value, out var type))
        {
            errors.Add("activityType", ActivityTypeMessage);
        }

        return type;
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

        if (!Domain.Challenges.ActivityType.TryParse(value, out var type))
        {
            errors.Add("activityType", FilterMessage);
        }

        return type;
    }

    /// <summary><c>startDate</c>: a required date, on or after the administrator's <paramref name="today"/> (FR-002).</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="today">The administrator's validated day, or null when <c>today</c> itself failed.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? StartDate(string? value, DateOnly? today, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!TryParseDate(value, out var start))
        {
            errors.Add("startDate", StartDateMissingMessage);
            return null;
        }

        if (today is { } day && start < day)
        {
            errors.Add("startDate", StartDateMessage);
            return null;
        }

        return start;
    }

    /// <summary>
    /// <c>endDate</c>: a required date, on or after the start, and at most 90 days counting both ends
    /// (FR-002). The span checks need a valid start.
    /// </summary>
    /// <param name="value">The raw value.</param>
    /// <param name="start">The valid start date, or null.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The date, or null.</returns>
    public static DateOnly? EndDate(string? value, DateOnly? start, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!TryParseDate(value, out var end))
        {
            errors.Add("endDate", EndDateMissingMessage);
            return null;
        }

        if (start is { } first)
        {
            if (end < first)
            {
                errors.Add("endDate", EndBeforeStartMessage);
                return null;
            }

            if (new ChallengeWindow(first, end, 1).DayCount > ChallengeWindow.MaxDays)
            {
                errors.Add("endDate", TooLongMessage);
                return null;
            }
        }

        return end;
    }

    /// <summary>
    /// <c>target</c>: a required whole number from 1 to the challenge's number of days (FR-002). When the
    /// dates aren't valid, the range is 1 to 90.
    /// </summary>
    /// <param name="value">The raw JSON value.</param>
    /// <param name="start">The valid start date, or null.</param>
    /// <param name="end">The valid end date, or null.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The target, or null.</returns>
    public static int? Target(JsonElement? value, DateOnly? start, DateOnly? end, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var days = start is { } first && end is { } last ? new ChallengeWindow(first, last, 1).DayCount : ChallengeWindow.MaxDays;
        if (value is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt32(out var target) || target < 1 || target > days)
        {
            errors.Add("target", TargetMessage(days));
            return null;
        }

        return target;
    }

    /// <summary>The <c>target</c> message for a challenge of <paramref name="days"/> days.</summary>
    /// <param name="days">The number of days.</param>
    /// <returns>The message.</returns>
    public static string TargetMessage(int days) =>
        string.Create(CultureInfo.InvariantCulture, $"Choose a target from 1 to {days} days.");

    /// <summary>The repeatable <c>status</c> list filter: every status when absent.</summary>
    /// <param name="values">The raw values.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The distinct statuses, in contract order; empty means every status.</returns>
    public static IReadOnlyList<ChallengeStatus> StatusFilter(IReadOnlyCollection<string?>? values, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (values is null || values.Count == 0)
        {
            return [];
        }

        var statuses = new List<ChallengeStatus>();
        foreach (var value in values)
        {
            if (!ChallengeStatus.TryParse(value, out var status))
            {
                errors.Add("status", StatusMessage);
                continue;
            }

            statuses.Add(status);
        }

        return ChallengeStatus.All.Where(statuses.Contains).ToList();
    }

    /// <summary><c>from</c> and <c>to</c>: optional dates, <c>to</c> on or after <c>from</c>.</summary>
    /// <param name="from">The raw <c>from</c>.</param>
    /// <param name="to">The raw <c>to</c>.</param>
    /// <param name="errors">Collects the failures.</param>
    /// <returns>The range ends; null where absent or invalid.</returns>
    public static (DateOnly? From, DateOnly? To) Range(string? from, string? to, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        DateOnly? start = null;
        DateOnly? end = null;
        if (!string.IsNullOrEmpty(from))
        {
            if (TryParseDate(from, out var parsed))
            {
                start = parsed;
            }
            else
            {
                errors.Add("from", DateMessage);
            }
        }

        if (!string.IsNullOrEmpty(to))
        {
            if (TryParseDate(to, out var parsed))
            {
                end = parsed;
            }
            else
            {
                errors.Add("to", DateMessage);
            }
        }

        if (start is { } first && end is { } last && last < first)
        {
            errors.Add("to", EndBeforeStartMessage);
        }

        return (start, end);
    }

    /// <summary><c>joined</c>: optional, <c>true</c> or <c>false</c>.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The flag, or null when absent or invalid.</returns>
    public static bool? Joined(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (string.Equals(value, "true", StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(value, "false", StringComparison.Ordinal))
        {
            return false;
        }

        errors.Add("joined", FilterMessage);
        return null;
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
