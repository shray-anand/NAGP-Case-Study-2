using System.Diagnostics.CodeAnalysis;
using TeamPulse.Identity.Domain.Common;

namespace TeamPulse.Identity.Domain.Users;

/// <summary>Whether an account can sign in (data-model.md section 2, FR-022).</summary>
public sealed record AccountStatus
{
    #region Constants and fields

    /// <summary>The account can sign in.</summary>
    public static readonly AccountStatus Active = new("active");

    /// <summary>Sign-in is refused; existing sessions run until they expire.</summary>
    public static readonly AccountStatus Deactivated = new("deactivated");

    #endregion

    #region Constructors

    /// <summary>Creates one of the two statuses.</summary>
    private AccountStatus(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Both statuses.</summary>
    public static IReadOnlyList<AccountStatus> All { get; } = [Active, Deactivated];

    /// <summary>The stored value, for example <c>active</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The status with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="status">The status, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a status.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out AccountStatus? status)
    {
        status = All.FirstOrDefault(s => string.Equals(s.Value, value, StringComparison.Ordinal));
        return status is not null;
    }

    /// <summary>The status with value <paramref name="value"/>, which must be valid, such as a stored one.</summary>
    /// <param name="value">A status value.</param>
    /// <returns>The status.</returns>
    /// <exception cref="DomainException">The value names no status.</exception>
    public static AccountStatus Parse(string value) =>
        TryParse(value, out var status) ? status : throw new DomainException(DomainRule.InvalidValue, "Unknown status.");

    /// <summary>The status's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
