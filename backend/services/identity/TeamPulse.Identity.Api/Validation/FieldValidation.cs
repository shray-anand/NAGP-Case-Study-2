using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using TeamPulse.BuildingBlocks.Authentication;

namespace TeamPulse.Identity.Validation;

/// <summary>
/// Field errors collected for one request. They become a <c>400</c> <c>ValidationProblem</c> with
/// <c>errors</c> keyed by the request's camelCase field names (FR-036, research R9).
/// </summary>
public sealed class FieldErrors
{
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);

    public bool HasErrors => _errors.Count > 0;

    public IReadOnlyDictionary<string, string[]> Errors =>
        _errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal);

    public void Add(string field, string message)
    {
        if (!_errors.TryGetValue(field, out var messages))
        {
            _errors[field] = messages = [];
        }

        if (!messages.Contains(message, StringComparer.Ordinal))
        {
            messages.Add(message);
        }
    }

    /// <summary>The <c>400</c> response for these errors.</summary>
    public ValidationProblem ToProblem() => TypedResults.ValidationProblem(Errors);
}

/// <summary>
/// The field rules of data-model.md section 5. Each takes the raw value, adds an error with the
/// rule's message when it fails, and returns the cleaned value (or <c>null</c> on failure).
/// Validation trims first, except for passwords, so lengths are checked after trimming. Query
/// values arrive as raw strings ("Binding"), so a malformed <c>page</c> or <c>teamId</c> is a field
/// error, never a framework binding error.
/// </summary>
public static class FieldRules
{
    public const string EmailMessage = "Enter a valid email address.";
    public const string RegistrationPasswordMessage = "Use 12 to 128 characters.";
    public const string SignInPasswordMessage = "Enter your password.";
    public const string DisplayNameMessage = "Use 1 to 100 characters.";
    public const string TeamIdMessage = "Choose a team.";
    public const string TeamNameMessage = "Use 1 to 60 characters.";
    public const string RoleMessage = "Choose a role.";
    public const string ManagedTeamIdMessage = "Choose the team this manager views.";
    public const string StatusMessage = "Choose a status.";
    public const string OutOfRangeMessage = "Out of range.";

    public const int PasswordMinLength = 12;
    public const int PasswordMaxLength = 128;
    public const int SignInPasswordMaxLength = 1024;
    public const int DisplayNameMaxLength = 100;
    public const int TeamNameMaxLength = 60;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public const string Active = "active";
    public const string Deactivated = "deactivated";

    private static readonly string[] Statuses = [Active, Deactivated];

    public static string? Email(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var normalized = value is null ? null : EmailAddress.Normalize(value);
        if (normalized is null || !EmailAddress.IsValid(normalized))
        {
            errors.Add("email", EmailMessage);
            return null;
        }

        return normalized;
    }

    /// <summary>12 to 128 Unicode scalar values, not trimmed (FR-004).</summary>
    public static string? RegistrationPassword(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var length = value is null ? 0 : ScalarLength(value);
        if (value is null || length < PasswordMinLength || length > PasswordMaxLength)
        {
            errors.Add("password", RegistrationPasswordMessage);
            return null;
        }

        return value;
    }

    /// <summary>
    /// Not empty and at most 1024 scalar values, not trimmed. There is no minimum, so the rule
    /// can't help anyone guess passwords; the maximum bounds the hashing input.
    /// </summary>
    public static string? SignInPassword(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value) || ScalarLength(value) > SignInPasswordMaxLength)
        {
            errors.Add("password", SignInPasswordMessage);
            return null;
        }

        return value;
    }

    public static string? DisplayName(string? value, FieldErrors errors) =>
        TrimmedText(value, DisplayNameMaxLength, "displayName", DisplayNameMessage, errors);

    /// <summary>A team name (<c>name</c> in the create-team request).</summary>
    public static string? TeamName(string? value, FieldErrors errors) =>
        TrimmedText(value, TeamNameMaxLength, "name", TeamNameMessage, errors);

    /// <summary>Registration: a required UUID. Whether the team exists is checked by the endpoint.</summary>
    public static Guid? TeamId(string? value, FieldErrors errors) => RequiredId(value, "teamId", TeamIdMessage, errors);

    /// <summary>The user-list filter: optional, a UUID when given.</summary>
    public static Guid? TeamIdFilter(string? value, FieldErrors errors) =>
        string.IsNullOrEmpty(value) ? null : RequiredId(value, "teamId", TeamIdMessage, errors);

    public static string? Role(string? value, FieldErrors errors) => OneOf(value, Roles.All, "role", RoleMessage, errors);

    public static string? RoleFilter(string? value, FieldErrors errors) =>
        string.IsNullOrEmpty(value) ? null : Role(value, errors);

    /// <summary>
    /// Required and a UUID when <paramref name="role"/> is <c>manager</c>; ignored (null) for any
    /// other role. Whether the team exists is checked by the endpoint.
    /// </summary>
    public static Guid? ManagedTeamId(string? role, string? value, FieldErrors errors) =>
        role == Roles.Manager ? RequiredId(value, "managedTeamId", ManagedTeamIdMessage, errors) : null;

    public static string? Status(string? value, FieldErrors errors) => OneOf(value, Statuses, "status", StatusMessage, errors);

    public static string? StatusFilter(string? value, FieldErrors errors) =>
        string.IsNullOrEmpty(value) ? null : Status(value, errors);

    /// <summary><c>page</c>: 1 or more, default 1.</summary>
    public static int Page(string? value, FieldErrors errors) =>
        Integer(value, "page", min: 1, max: int.MaxValue, fallback: 1, errors);

    /// <summary><c>pageSize</c>: 1 to 100, default 20.</summary>
    public static int PageSize(string? value, FieldErrors errors) =>
        Integer(value, "pageSize", min: 1, max: MaxPageSize, fallback: DefaultPageSize, errors);

    /// <summary>Length in Unicode scalar values, so an emoji counts once.</summary>
    public static int ScalarLength(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var count = 0;
        foreach (var _ in value.EnumerateRunes())
        {
            count++;
        }

        return count;
    }

    private static string? TrimmedText(string? value, int maxLength, string field, string message, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || ScalarLength(trimmed) > maxLength)
        {
            errors.Add(field, message);
            return null;
        }

        return trimmed;
    }

    private static Guid? RequiredId(string? value, string field, string message, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (value is null || !Guid.TryParseExact(value.Trim(), "D", out var id))
        {
            errors.Add(field, message);
            return null;
        }

        return id;
    }

    private static string? OneOf(string? value, IEnumerable<string> allowed, string field, string message, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (value is null || !allowed.Contains(value, StringComparer.Ordinal))
        {
            errors.Add(field, message);
            return null;
        }

        return value;
    }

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
}
