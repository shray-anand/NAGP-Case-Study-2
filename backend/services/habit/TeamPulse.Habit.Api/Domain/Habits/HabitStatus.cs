using System.Diagnostics.CodeAnalysis;
using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits;

/// <summary>
/// A habit's place in its lifecycle (data-model.md section 1): active, then completed or archived.
/// Nothing returns to active (FR-005, FR-006).
/// </summary>
public sealed record HabitStatus
{
    #region Constants and fields

    /// <summary>Accepts activity entries. Counts towards the 50-active limit.</summary>
    public static readonly HabitStatus Active = new("active");

    /// <summary>Finished for good: keeps its history, accepts no entries.</summary>
    public static readonly HabitStatus Completed = new("completed");

    /// <summary>Put away: visible to its owner only, accepts no entries or edits.</summary>
    public static readonly HabitStatus Archived = new("archived");

    /// <summary>The longest value, the column width.</summary>
    public const int MaxLength = 16;

    #endregion

    #region Constructors

    /// <summary>Creates one of the three statuses.</summary>
    private HabitStatus(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Every status, in lifecycle order.</summary>
    public static IReadOnlyList<HabitStatus> All { get; } = [Active, Completed, Archived];

    /// <summary>The stored and serialised value, for example <c>completed</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The status with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="status">The status, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a status.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out HabitStatus? status)
    {
        status = All.FirstOrDefault(s => string.Equals(s.Value, value, StringComparison.Ordinal));
        return status is not null;
    }

    /// <summary>The status with value <paramref name="value"/>, which must be valid, such as a stored one.</summary>
    /// <param name="value">A status value.</param>
    /// <returns>The status.</returns>
    /// <exception cref="DomainException">The value names no status.</exception>
    public static HabitStatus Parse(string value) =>
        TryParse(value, out var status) ? status : throw new DomainException(DomainRule.InvalidValue, "Unknown habit status.");

    /// <summary>The status's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
