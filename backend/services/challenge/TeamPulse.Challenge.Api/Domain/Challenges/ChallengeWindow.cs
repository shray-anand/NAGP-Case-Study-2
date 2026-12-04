using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Domain.Challenges;

/// <summary>
/// A challenge's dates and target, and the calendar rules on them (FR-002, FR-003, FR-005, data-model.md
/// section 1, research R3): the end on or after the start, at most 90 days counting both ends, and a
/// target from 1 to the number of days. Dates are calendar days with no time zone.
/// </summary>
/// <param name="StartDate">The first day.</param>
/// <param name="EndDate">The last day.</param>
/// <param name="Target">The done days each participant aims for.</param>
public sealed record ChallengeWindow(DateOnly StartDate, DateOnly EndDate, int Target)
{
    #region Constants and fields

    /// <summary>The longest challenge, in days counting both ends (FR-002).</summary>
    public const int MaxDays = 90;

    #endregion

    #region Properties

    /// <summary>The number of days, counting both ends: <c>end − start + 1</c>.</summary>
    public int DayCount => EndDate.DayNumber - StartDate.DayNumber + 1;

    /// <summary>
    /// The last day a member can join and still reach the target: <c>end − target + 1</c> (FR-005,
    /// clarification Q3). Never before the start date, because the target is at most the number of days.
    /// </summary>
    public DateOnly LastDayToJoin => EndDate.AddDays(1 - Target);

    #endregion

    #region Public methods

    /// <summary>The window for a new challenge, checked against the administrator's <paramref name="today"/>.</summary>
    /// <param name="startDate">The first day.</param>
    /// <param name="endDate">The last day.</param>
    /// <param name="target">The done days each participant aims for.</param>
    /// <param name="today">The administrator's validated calendar day.</param>
    /// <returns>The window.</returns>
    /// <exception cref="DomainException">
    /// <see cref="DomainRule.StartsInPast"/>, <see cref="DomainRule.EndsBeforeStart"/>,
    /// <see cref="DomainRule.TooLong"/> or <see cref="DomainRule.TargetOutOfRange"/>.
    /// </exception>
    public static ChallengeWindow Create(DateOnly startDate, DateOnly endDate, int target, DateOnly today)
    {
        if (startDate < today)
        {
            throw new DomainException(DomainRule.StartsInPast, "The challenge can't start in the past.");
        }

        if (endDate < startDate)
        {
            throw new DomainException(DomainRule.EndsBeforeStart, "End on or after the start date.");
        }

        var window = new ChallengeWindow(startDate, endDate, target);
        if (window.DayCount > MaxDays)
        {
            throw new DomainException(DomainRule.TooLong, "A challenge can last at most 90 days.");
        }

        if (target < 1 || target > window.DayCount)
        {
            throw new DomainException(DomainRule.TargetOutOfRange, $"Choose a target from 1 to {window.DayCount} days.");
        }

        return window;
    }

    /// <summary>The status on <paramref name="today"/> (FR-003).</summary>
    /// <param name="today">The caller's calendar day.</param>
    /// <returns>Upcoming, active or ended.</returns>
    public ChallengeStatus StatusOn(DateOnly today) =>
        today < StartDate ? ChallengeStatus.Upcoming
        : today <= EndDate ? ChallengeStatus.Active
        : ChallengeStatus.Ended;

    /// <summary>Whether a member can still join on <paramref name="today"/>: on or before <see cref="LastDayToJoin"/>.</summary>
    /// <param name="today">The member's calendar day.</param>
    /// <returns>True while the target can still be reached.</returns>
    public bool AllowsJoiningOn(DateOnly today) => today <= LastDayToJoin;

    #endregion
}
