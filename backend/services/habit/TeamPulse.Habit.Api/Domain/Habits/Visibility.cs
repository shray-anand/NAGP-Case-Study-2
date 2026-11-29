using System.Diagnostics.CodeAnalysis;
using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits;

/// <summary>
/// Who can see a habit (FR-003, data-model.md section 1): the owner only, or also the owner's team,
/// read-only. A manager's managed team and the admin role grant nothing more (FR-012).
/// </summary>
public sealed record Visibility
{
    #region Constants and fields

    /// <summary>The owner only. The default.</summary>
    public static readonly Visibility Private = new("private");

    /// <summary>The owner, plus read-only members of the owner's team while the habit is active or completed.</summary>
    public static readonly Visibility TeamShared = new("team-shared");

    /// <summary>The longest value, the column width.</summary>
    public const int MaxLength = 16;

    #endregion

    #region Constructors

    /// <summary>Creates one of the two visibilities.</summary>
    private Visibility(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Both visibilities.</summary>
    public static IReadOnlyList<Visibility> All { get; } = [Private, TeamShared];

    /// <summary>The stored and serialised value, for example <c>team-shared</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The visibility with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="visibility">The visibility, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a visibility.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out Visibility? visibility)
    {
        visibility = All.FirstOrDefault(v => string.Equals(v.Value, value, StringComparison.Ordinal));
        return visibility is not null;
    }

    /// <summary>The visibility with value <paramref name="value"/>, which must be valid.</summary>
    /// <param name="value">A visibility value.</param>
    /// <returns>The visibility.</returns>
    /// <exception cref="DomainException">The value names no visibility.</exception>
    public static Visibility Parse(string value) =>
        TryParse(value, out var visibility) ? visibility : throw new DomainException(DomainRule.InvalidValue, "Unknown visibility.");

    /// <summary>The visibility's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
