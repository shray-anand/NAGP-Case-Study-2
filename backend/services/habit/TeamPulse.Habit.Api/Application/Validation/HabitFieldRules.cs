using System.Globalization;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Habits.Domain.Common;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Validation;

/// <summary>
/// The Habit field rules of data-model.md section 8. Each takes the raw value, adds an error keyed by
/// the camelCase request field when it fails, and returns the cleaned value or domain value object.
/// Query values arrive as raw strings, so a malformed value is a field error, never a binding error.
/// </summary>
public static class HabitFieldRules
{
    #region Constants and fields

    /// <summary>The <c>name</c> message.</summary>
    public const string NameMessage = "Enter a name of up to 80 characters.";

    /// <summary>The <c>description</c> message.</summary>
    public const string DescriptionMessage = "Use up to 500 characters.";

    /// <summary>The create <c>activityType</c> message.</summary>
    public const string ActivityTypeMessage = "Choose an activity type.";

    /// <summary>The edit <c>activityType</c> message.</summary>
    public const string ActivityTypeFixedMessage = "The activity type can't be changed.";

    /// <summary>The <c>visibility</c> message.</summary>
    public const string VisibilityMessage = "Choose who can see this habit.";

    /// <summary>The habit-status <c>status</c> message.</summary>
    public const string StatusMessage = "Choose completed or archived.";

    /// <summary>The <c>q</c> message.</summary>
    public const string SearchMessage = "Use up to 80 characters.";

    /// <summary>The list-filter message for <c>status</c> and <c>activityType</c>.</summary>
    public const string FilterMessage = "Choose a valid filter.";

    /// <summary>The <c>page</c> and <c>pageSize</c> message, as slice 3.</summary>
    public const string OutOfRangeMessage = "Out of range.";

    /// <summary>The longest search text, after trimming.</summary>
    public const int SearchMaxLength = 80;

    /// <summary>The page size when <c>pageSize</c> is missing.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest <c>pageSize</c>.</summary>
    public const int MaxPageSize = 100;

    #endregion

    #region Public methods

    /// <summary>A required name: 1 to 80 characters after trimming.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The name, or null.</returns>
    public static HabitName? Name(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!HabitName.TryCreate(value, out var name))
        {
            errors.Add("name", NameMessage);
        }

        return name;
    }

    /// <summary>An optional description: up to 500 characters after trimming; empty means none.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The description, or null for none or on failure.</returns>
    public static HabitDescription? Description(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!HabitDescription.TryCreate(value, out var description))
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
        if (!Domain.Habits.ActivityType.TryParse(value, out var type))
        {
            errors.Add("activityType", ActivityTypeMessage);
        }

        return type;
    }

    /// <summary>
    /// Edit: the activity type may be sent back unchanged. Absent passes; a value that isn't
    /// <paramref name="stored"/> fails with "can't be changed".
    /// </summary>
    /// <param name="value">The raw value, or null when absent.</param>
    /// <param name="stored">The habit's activity type.</param>
    /// <param name="errors">Collects the failure.</param>
    public static void UnchangedActivityType(string? value, ActivityType stored, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(errors);
        if (value is not null && !string.Equals(value, stored.Value, StringComparison.Ordinal))
        {
            errors.Add("activityType", ActivityTypeFixedMessage);
        }
    }

    /// <summary>Create: absent means private; otherwise private or team-shared.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The visibility, or null on failure.</returns>
    public static Visibility? VisibilityOrPrivate(string? value, FieldErrors errors) =>
        value is null ? Domain.Habits.Visibility.Private : Visibility(value, errors);

    /// <summary>Edit: a required visibility, private or team-shared.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The visibility, or null.</returns>
    public static Visibility? Visibility(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!Domain.Habits.Visibility.TryParse(value, out var visibility))
        {
            errors.Add("visibility", VisibilityMessage);
        }

        return visibility;
    }

    /// <summary>The status body: completed or archived. Nothing returns to active.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The target status, or null.</returns>
    public static HabitStatus? TargetStatus(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!HabitStatus.TryParse(value, out var status) || status == HabitStatus.Active)
        {
            errors.Add("status", StatusMessage);
            return null;
        }

        return status;
    }

    /// <summary><c>q</c>: optional, up to 80 characters after trimming; empty means no search.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The trimmed search text, or null.</returns>
    public static string? Search(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (Text.ScalarLength(trimmed) > SearchMaxLength)
        {
            errors.Add("q", SearchMessage);
            return null;
        }

        return trimmed;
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

        if (!Domain.Habits.ActivityType.TryParse(value, out var type))
        {
            errors.Add("activityType", FilterMessage);
        }

        return type;
    }

    /// <summary>The repeatable <c>status</c> list filter: active and completed when absent.</summary>
    /// <param name="values">The raw values.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The distinct statuses, in lifecycle order.</returns>
    public static IReadOnlyList<HabitStatus> StatusFilter(IReadOnlyCollection<string?>? values, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (values is null || values.Count == 0)
        {
            return [HabitStatus.Active, HabitStatus.Completed];
        }

        var statuses = new List<HabitStatus>();
        foreach (var value in values)
        {
            if (!HabitStatus.TryParse(value, out var status))
            {
                errors.Add("status", FilterMessage);
                continue;
            }

            statuses.Add(status);
        }

        return HabitStatus.All.Where(statuses.Contains).ToList();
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

    #endregion
}
