using System.Diagnostics.CodeAnalysis;
using TeamPulse.Tracking.Domain.Common;

namespace TeamPulse.Tracking.Domain.Entries;

/// <summary>How a member logged a day of a habit (data-model.md section 2): done or missed.</summary>
public sealed record EntryStatus
{
    #region Constants and fields

    /// <summary>The member did the habit that day.</summary>
    public static readonly EntryStatus Done = new("done");

    /// <summary>The member missed the habit that day.</summary>
    public static readonly EntryStatus Missed = new("missed");

    /// <summary>The longest value, the column width.</summary>
    public const int MaxLength = 8;

    #endregion

    #region Constructors

    /// <summary>Creates one of the two statuses.</summary>
    private EntryStatus(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Both statuses.</summary>
    public static IReadOnlyList<EntryStatus> All { get; } = [Done, Missed];

    /// <summary>The stored and serialised value, for example <c>done</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The status with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="status">The status, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a status.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out EntryStatus? status)
    {
        status = All.FirstOrDefault(s => string.Equals(s.Value, value, StringComparison.Ordinal));
        return status is not null;
    }

    /// <summary>The status with value <paramref name="value"/>, which must be valid, such as a stored one.</summary>
    /// <param name="value">A status value.</param>
    /// <returns>The status.</returns>
    /// <exception cref="DomainException">The value names no status.</exception>
    public static EntryStatus Parse(string value) =>
        TryParse(value, out var status) ? status : throw new DomainException(DomainRule.InvalidValue, "Unknown entry status.");

    /// <summary>The status's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
