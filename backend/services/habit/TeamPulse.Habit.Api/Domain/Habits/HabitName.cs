using System.Diagnostics.CodeAnalysis;
using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits;

/// <summary>
/// A habit's name: trimmed, 1 to 80 Unicode scalar values (FR-009, data-model.md section 1).
/// Duplicates are allowed. Never logged or published (FR-025, FR-036).
/// </summary>
public sealed record HabitName
{
    #region Constants and fields

    /// <summary>The longest name, in Unicode scalar values.</summary>
    public const int MaxLength = 80;

    #endregion

    #region Constructors

    /// <summary>Wraps a name that already satisfies the rules.</summary>
    private HabitName(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>The trimmed name.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The name for <paramref name="raw"/> after trimming, when it is 1 to 80 characters.</summary>
    /// <param name="raw">The raw name.</param>
    /// <param name="name">The name, when valid.</param>
    /// <returns>True when the trimmed name is valid.</returns>
    public static bool TryCreate(string? raw, [NotNullWhen(true)] out HabitName? name)
    {
        var trimmed = raw?.Trim();
        name = Text.IsTrimmedWithin(trimmed, MaxLength) ? new HabitName(trimmed!) : null;
        return name is not null;
    }

    /// <summary>The name for <paramref name="raw"/>, which must be valid.</summary>
    /// <param name="raw">The raw name.</param>
    /// <returns>The name.</returns>
    /// <exception cref="DomainException">The trimmed name is empty or longer than 80 characters.</exception>
    public static HabitName Create(string raw) =>
        TryCreate(raw, out var name) ? name : throw new DomainException(DomainRule.InvalidValue, "A habit name must be 1 to 80 characters.");

    /// <summary>Hides the name from accidental logging: use <see cref="Value"/> on purpose.</summary>
    /// <returns>A placeholder, never the name.</returns>
    public override string ToString() => nameof(HabitName);

    #endregion
}
