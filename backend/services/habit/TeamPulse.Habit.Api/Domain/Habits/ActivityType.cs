using System.Diagnostics.CodeAnalysis;
using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits;

/// <summary>
/// The kind of wellness activity a habit tracks (FR-002, data-model.md section 4). The canonical list
/// is <c>ActivityType</c> in <c>contracts/openapi/habit.yaml</c>; a test keeps <see cref="All"/> equal
/// to it, in the same order. A habit's type never changes after creation (FR-004).
/// </summary>
public sealed record ActivityType
{
    #region Constants and fields

    /// <summary>Exercise.</summary>
    public static readonly ActivityType Exercise = new("exercise");

    /// <summary>Hydration.</summary>
    public static readonly ActivityType Hydration = new("hydration");

    /// <summary>Sleep.</summary>
    public static readonly ActivityType Sleep = new("sleep");

    /// <summary>Mindfulness.</summary>
    public static readonly ActivityType Mindfulness = new("mindfulness");

    /// <summary>Nutrition.</summary>
    public static readonly ActivityType Nutrition = new("nutrition");

    /// <summary>The longest value, the column width.</summary>
    public const int MaxLength = 16;

    #endregion

    #region Constructors

    /// <summary>Creates one of the fixed types.</summary>
    private ActivityType(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Every activity type, in the canonical order.</summary>
    public static IReadOnlyList<ActivityType> All { get; } = [Exercise, Hydration, Sleep, Mindfulness, Nutrition];

    /// <summary>The stored and serialised value, for example <c>hydration</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The type with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="type">The type, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a type.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out ActivityType? type)
    {
        type = All.FirstOrDefault(t => string.Equals(t.Value, value, StringComparison.Ordinal));
        return type is not null;
    }

    /// <summary>The type with value <paramref name="value"/>, which must be valid, such as a stored one.</summary>
    /// <param name="value">A type value.</param>
    /// <returns>The type.</returns>
    /// <exception cref="DomainException">The value names no type.</exception>
    public static ActivityType Parse(string value) =>
        TryParse(value, out var type) ? type : throw new DomainException(DomainRule.InvalidValue, "Unknown activity type.");

    /// <summary>The type's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
