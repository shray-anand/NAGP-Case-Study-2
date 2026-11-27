using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using TeamPulse.Identity.Domain.Common;

namespace TeamPulse.Identity.Domain.Users;

/// <summary>
/// An email address (data-model.md section 5 <c>FieldRule.email</c>), always held trimmed and
/// lower-cased, so <c>Ana@Corp.com </c> and <c>ana@corp.com</c> are the same account.
/// </summary>
public sealed partial record EmailAddress
{
    #region Constants and fields

    /// <summary>The shortest valid address, after normalising.</summary>
    public const int MinLength = 3;

    /// <summary>The longest valid address, after normalising.</summary>
    public const int MaxLength = 254;

    #endregion

    #region Constructors

    /// <summary>Wraps an address that is already normalised and valid.</summary>
    private EmailAddress(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>The normalised address: the stored and compared form.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The stored and compared form of an address: trimmed and lower-cased.</summary>
    /// <param name="value">The address as entered.</param>
    /// <returns>The normalised address, which may still be invalid.</returns>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Trim().ToLowerInvariant();
    }

    /// <summary>Normalises and validates an address as entered.</summary>
    /// <param name="value">The address as entered, or null.</param>
    /// <param name="email">The address, when valid.</param>
    /// <returns>True when the address has a valid length and shape.</returns>
    public static bool TryCreate(string? value, [NotNullWhen(true)] out EmailAddress? email)
    {
        var normalized = value is null ? null : Normalize(value);
        email = normalized is not null && IsValid(normalized) ? new EmailAddress(normalized) : null;
        return email is not null;
    }

    /// <summary>Normalises and validates an address that must be valid, such as a stored one.</summary>
    /// <param name="value">The address.</param>
    /// <returns>The address.</returns>
    /// <exception cref="DomainException">The address is invalid.</exception>
    public static EmailAddress Create(string value) =>
        TryCreate(value, out var email)
            ? email
            : throw new DomainException(DomainRule.InvalidValue, "The email address is not valid.");

    /// <summary>The normalised address.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion

    #region Private methods

    /// <summary>Whether a normalised address has a valid length and shape.</summary>
    private static bool IsValid(string normalized) =>
        normalized.Length is >= MinLength and <= MaxLength && Shape().IsMatch(normalized);

    /// <summary>Something, an <c>@</c>, something, a dot, something; no spaces and one <c>@</c>.</summary>
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    #endregion
}
