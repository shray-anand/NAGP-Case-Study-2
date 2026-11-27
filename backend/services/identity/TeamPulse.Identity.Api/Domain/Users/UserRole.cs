using System.Diagnostics.CodeAnalysis;
using TeamPulse.Identity.Domain.Common;

namespace TeamPulse.Identity.Domain.Users;

/// <summary>
/// A user's role (data-model.md section 2). The values are those of the token's <c>role</c> claim;
/// a unit test keeps them equal to BuildingBlocks' <c>Roles</c>.
/// </summary>
public sealed record UserRole
{
    #region Constants and fields

    /// <summary>Sees their own data only. Every registered user starts here (FR-002).</summary>
    public static readonly UserRole Employee = new("employee");

    /// <summary>Sees one managed team's aggregates (FR-020).</summary>
    public static readonly UserRole Manager = new("manager");

    /// <summary>Manages teams, roles and account status.</summary>
    public static readonly UserRole Admin = new("admin");

    #endregion

    #region Constructors

    /// <summary>Creates one of the three roles.</summary>
    private UserRole(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Every role, in order of increasing privilege.</summary>
    public static IReadOnlyList<UserRole> All { get; } = [Employee, Manager, Admin];

    /// <summary>The stored and claimed value, for example <c>manager</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The role with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="role">The role, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a role.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out UserRole? role)
    {
        role = All.FirstOrDefault(r => string.Equals(r.Value, value, StringComparison.Ordinal));
        return role is not null;
    }

    /// <summary>The role with value <paramref name="value"/>, which must be valid, such as a stored one.</summary>
    /// <param name="value">A role value.</param>
    /// <returns>The role.</returns>
    /// <exception cref="DomainException">The value names no role.</exception>
    public static UserRole Parse(string value) =>
        TryParse(value, out var role) ? role : throw new DomainException(DomainRule.InvalidValue, "Unknown role.");

    /// <summary>The role's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
