using TeamPulse.Challenges.Application.Challenges.Models;

namespace TeamPulse.Challenges.Api.Challenges.Contracts;

/// <summary><c>Challenge</c> in the contract (contracts/openapi/challenge.yaml). No creator, no participants (FR-017).</summary>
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
/// <param name="CanJoin">Whether the caller can still join.</param>
public sealed record ChallengeResponse(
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

    /// <summary>The response for <paramref name="challenge"/>.</summary>
    /// <param name="challenge">The use case's model.</param>
    /// <returns>The response.</returns>
    public static ChallengeResponse From(ChallengeModel challenge)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        return new ChallengeResponse(
            challenge.Id,
            challenge.Name,
            challenge.Description,
            challenge.ActivityType,
            challenge.StartDate,
            challenge.EndDate,
            challenge.Target,
            challenge.Status,
            challenge.LastDayToJoin,
            challenge.Joined,
            challenge.CanJoin);
    }

    #endregion
}
