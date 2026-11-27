using System.Globalization;
using TeamPulse.Identity.Application.Common;
using TeamPulse.Identity.Domain.Common;
using TeamPulse.Identity.Domain.Teams;
using TeamPulse.Identity.Domain.Users;

namespace TeamPulse.Identity.Application.Validation;

/// <summary>
/// The field rules of data-model.md section 5. Each takes the raw value, adds an error with the
/// rule's message when it fails, and returns the cleaned value (or <c>null</c> on failure). Where a
/// domain value object exists, the rule returns it, so the domain never sees an unchecked value.
/// Validation trims first, except for passwords, so lengths are checked after trimming. Query values
/// arrive as raw strings, so a malformed <c>page</c> or <c>teamId</c> is a field error, never a
/// framework binding error.
/// </summary>
public static class FieldRules
{
    #region Constants and fields

    /// <summary>The <c>email</c> message.</summary>
    public const string EmailMessage = "Enter a valid email address.";

    /// <summary>The registration <c>password</c> message.</summary>
    public const string RegistrationPasswordMessage = "Use 12 to 128 characters.";

    /// <summary>The sign-in <c>password</c> message.</summary>
    public const string SignInPasswordMessage = "Enter your password.";

    /// <summary>The <c>displayName</c> message.</summary>
    public const string DisplayNameMessage = "Use 1 to 100 characters.";

    /// <summary>The <c>teamId</c> message.</summary>
    public const string TeamIdMessage = "Choose a team.";

    /// <summary>The team <c>name</c> message.</summary>
    public const string TeamNameMessage = "Use 1 to 60 characters.";

    /// <summary>The <c>role</c> message.</summary>
    public const string RoleMessage = "Choose a role.";

    /// <summary>The <c>managedTeamId</c> message.</summary>
    public const string ManagedTeamIdMessage = "Choose the team this manager views.";

    /// <summary>The <c>status</c> message.</summary>
    public const string StatusMessage = "Choose a status.";

    /// <summary>The <c>page</c> and <c>pageSize</c> message.</summary>
    public const string OutOfRangeMessage = "Out of range.";

    /// <summary>The shortest registration password, in scalar values (FR-004).</summary>
    public const int PasswordMinLength = 12;

    /// <summary>The longest registration password, in scalar values (FR-004).</summary>
    public const int PasswordMaxLength = 128;

    /// <summary>The longest sign-in password: bounds the hashing input.</summary>
    public const int SignInPasswordMaxLength = 1024;

    /// <summary>The page size when <c>pageSize</c> is missing.</summary>
    public const int DefaultPageSize = 20;

    /// <summary>The largest <c>pageSize</c>.</summary>
    public const int MaxPageSize = 100;

    #endregion

    #region Public methods

    /// <summary>A required email address, trimmed and lower-cased.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The address, or null.</returns>
    public static EmailAddress? Email(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!EmailAddress.TryCreate(value, out var email))
        {
            errors.Add("email", EmailMessage);
            return null;
        }

        return email;
    }

    /// <summary>12 to 128 Unicode scalar values, not trimmed (FR-004).</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The password, or null.</returns>
    public static string? RegistrationPassword(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var length = value is null ? 0 : Text.ScalarLength(value);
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
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The password, or null.</returns>
    public static string? SignInPassword(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (string.IsNullOrEmpty(value) || Text.ScalarLength(value) > SignInPasswordMaxLength)
        {
            errors.Add("password", SignInPasswordMessage);
            return null;
        }

        return value;
    }

    /// <summary>A display name: 1 to 100 scalar values after trimming.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The trimmed name, or null.</returns>
    public static string? DisplayName(string? value, FieldErrors errors) =>
        TrimmedText(value, User.DisplayNameMaxLength, "displayName", DisplayNameMessage, errors);

    /// <summary>A team name (<c>name</c> in the create-team request): 1 to 60 scalar values after trimming.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The trimmed name, or null.</returns>
    public static string? TeamName(string? value, FieldErrors errors) =>
        TrimmedText(value, Team.NameMaxLength, "name", TeamNameMessage, errors);

    /// <summary>Registration: a required UUID. Whether the team exists is checked by the use case.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The ID, or null.</returns>
    public static Guid? TeamId(string? value, FieldErrors errors) => RequiredId(value, "teamId", TeamIdMessage, errors);

    /// <summary>The user-list filter: optional, a UUID when given.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The ID, or null when missing or invalid.</returns>
    public static Guid? TeamIdFilter(string? value, FieldErrors errors) =>
        string.IsNullOrEmpty(value) ? null : RequiredId(value, "teamId", TeamIdMessage, errors);

    /// <summary>A required role, matched exactly.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The role, or null.</returns>
    public static UserRole? Role(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!UserRole.TryParse(value, out var role))
        {
            errors.Add("role", RoleMessage);
            return null;
        }

        return role;
    }

    /// <summary>The user-list filter: optional, a role when given.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The role, or null when missing or invalid.</returns>
    public static UserRole? RoleFilter(string? value, FieldErrors errors) =>
        string.IsNullOrEmpty(value) ? null : Role(value, errors);

    /// <summary>
    /// Required and a UUID when <paramref name="role"/> is <c>manager</c>; ignored (null) for any
    /// other role. Whether the team exists is checked by the use case.
    /// </summary>
    /// <param name="role">The requested role, already validated.</param>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The ID, or null.</returns>
    public static Guid? ManagedTeamId(UserRole? role, string? value, FieldErrors errors) =>
        role == UserRole.Manager ? RequiredId(value, "managedTeamId", ManagedTeamIdMessage, errors) : null;

    /// <summary>A required status, matched exactly.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The status, or null.</returns>
    public static AccountStatus? Status(string? value, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (!AccountStatus.TryParse(value, out var status))
        {
            errors.Add("status", StatusMessage);
            return null;
        }

        return status;
    }

    /// <summary>The user-list filter: optional, a status when given.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The status, or null when missing or invalid.</returns>
    public static AccountStatus? StatusFilter(string? value, FieldErrors errors) =>
        string.IsNullOrEmpty(value) ? null : Status(value, errors);

    /// <summary><c>page</c>: 1 or more, default 1.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The page, or the default when missing or invalid.</returns>
    public static int Page(string? value, FieldErrors errors) =>
        Integer(value, "page", min: 1, max: int.MaxValue, fallback: 1, errors);

    /// <summary><c>pageSize</c>: 1 to 100, default 20.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="errors">Collects the failure.</param>
    /// <returns>The size, or the default when missing or invalid.</returns>
    public static int PageSize(string? value, FieldErrors errors) =>
        Integer(value, "pageSize", min: 1, max: MaxPageSize, fallback: DefaultPageSize, errors);

    /// <summary>Both paging parameters together.</summary>
    /// <param name="page">The raw <c>page</c>.</param>
    /// <param name="pageSize">The raw <c>pageSize</c>.</param>
    /// <param name="errors">Collects the failures.</param>
    /// <returns>The page request; meaningful only when no error was added.</returns>
    public static PageRequest Paging(string? page, string? pageSize, FieldErrors errors) =>
        new(Page(page, errors), PageSize(pageSize, errors));

    /// <summary>Length in Unicode scalar values, so an emoji counts once.</summary>
    /// <param name="value">The text to measure.</param>
    /// <returns>The number of scalar values.</returns>
    public static int ScalarLength(string value) => Text.ScalarLength(value);

    #endregion

    #region Private methods

    /// <summary>Required text: not empty and at most <paramref name="maxLength"/> scalar values after trimming.</summary>
    private static string? TrimmedText(string? value, int maxLength, string field, string message, FieldErrors errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var trimmed = value?.Trim();
        if (!Text.IsTrimmedWithin(trimmed, maxLength))
        {
            errors.Add(field, message);
            return null;
        }

        return trimmed;
    }

    /// <summary>A required UUID in the hyphenated <c>D</c> format.</summary>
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

    /// <summary>An optional integer within a range; the fallback when missing.</summary>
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
