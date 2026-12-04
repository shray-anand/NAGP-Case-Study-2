using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Application.Challenges.Models;

/// <summary>
/// One challenge as a caller sees it on their <c>today</c> (research R4): what the use cases return.
/// There is no creator (data-model.md section 1 <c>Challenge.created_by</c> is never returned), and
/// <see cref="Joined"/> is always the caller's own (FR-017).
/// </summary>
/// <param name="Id">The challenge ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, or null for none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="StartDate">The first day.</param>
/// <param name="EndDate">The last day.</param>
/// <param name="Target">The done days each participant aims for.</param>
/// <param name="Status">Upcoming, active or ended on the caller's <c>today</c>.</param>
/// <param name="LastDayToJoin">The end date minus the target plus one.</param>
/// <param name="Joined">Whether the caller has joined.</param>
/// <param name="CanJoin">Whether the caller hasn't joined and <c>today</c> is on or before <paramref name="LastDayToJoin"/>.</param>
public sealed record ChallengeModel(
    Guid Id,
    string Name,
    string? Description,
    string ActivityType,
    DateOnly StartDate,
    DateOnly EndDate,
    int Target,
    string Status,
    DateOnly LastDayToJoin,
    bool Joined,
    bool CanJoin)
{
    #region Public methods

    /// <summary>The model of <paramref name="challenge"/> for a caller on <paramref name="today"/>.</summary>
    /// <param name="challenge">The challenge.</param>
    /// <param name="joined">Whether the caller has joined.</param>
    /// <param name="today">The caller's calendar day.</param>
    /// <returns>The model.</returns>
    public static ChallengeModel From(Challenge challenge, bool joined, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        return new ChallengeModel(
            challenge.Id,
            challenge.Name.Value,
            challenge.Description?.Value,
            challenge.ActivityType.Value,
            challenge.StartDate,
            challenge.EndDate,
            challenge.Target,
            challenge.StatusOn(today).Value,
            challenge.LastDayToJoin,
            joined,
            !joined && challenge.AllowsJoiningOn(today));
    }

    #endregion
}
