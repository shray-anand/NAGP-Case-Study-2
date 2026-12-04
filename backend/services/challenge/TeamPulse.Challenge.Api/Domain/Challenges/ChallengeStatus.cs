using System.Diagnostics.CodeAnalysis;

namespace TeamPulse.Challenges.Domain.Challenges;

/// <summary>
/// Where a challenge is in its calendar on a given day (FR-003, data-model.md section 1 "Derived
/// values"): <see cref="Upcoming"/> before the start date, <see cref="Active"/> from the start date to
/// the end date, <see cref="Ended"/> after it. Never stored: always derived from the caller's <c>today</c>.
/// </summary>
public sealed record ChallengeStatus
{
    #region Constants and fields

    /// <summary>Before the start date.</summary>
    public static readonly ChallengeStatus Upcoming = new("upcoming");

    /// <summary>From the start date to the end date, both included.</summary>
    public static readonly ChallengeStatus Active = new("active");

    /// <summary>After the end date.</summary>
    public static readonly ChallengeStatus Ended = new("ended");

    #endregion

    #region Constructors

    /// <summary>Creates one of the fixed statuses.</summary>
    private ChallengeStatus(string value)
    {
        Value = value;
    }

    #endregion

    #region Properties

    /// <summary>Every status, in the contract's order.</summary>
    public static IReadOnlyList<ChallengeStatus> All { get; } = [Upcoming, Active, Ended];

    /// <summary>The serialised value, for example <c>active</c>.</summary>
    public string Value { get; }

    #endregion

    #region Public methods

    /// <summary>The status with value <paramref name="value"/>, compared ordinally.</summary>
    /// <param name="value">A raw value.</param>
    /// <param name="status">The status, when the value is one.</param>
    /// <returns>True when <paramref name="value"/> names a status.</returns>
    public static bool TryParse(string? value, [NotNullWhen(true)] out ChallengeStatus? status)
    {
        status = All.FirstOrDefault(s => string.Equals(s.Value, value, StringComparison.Ordinal));
        return status is not null;
    }

    /// <summary>The status's value.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString() => Value;

    #endregion
}
