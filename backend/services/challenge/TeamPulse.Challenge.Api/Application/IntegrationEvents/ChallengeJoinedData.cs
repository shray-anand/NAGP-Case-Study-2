namespace TeamPulse.Challenges.Application.IntegrationEvents;

/// <summary>
/// The <c>data</c> of <c>ChallengeJoined</c>, schema version 1
/// (<c>contracts/events/challenge-joined.schema.json</c>, data-model.md section 14). Every challenge
/// field <c>challenge-processor</c> needs to score the member without reading this service's database
/// (D14). Identifiers, dates and counts only: never a name or description (FR-032).
/// </summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="UserId">The member who joined.</param>
/// <param name="TeamId">The member's team.</param>
/// <param name="ActivityType">The challenge's activity type.</param>
/// <param name="StartDate">The challenge's first day.</param>
/// <param name="EndDate">The challenge's last day.</param>
/// <param name="Target">The challenge's target.</param>
/// <param name="JoinedOn">The member's calendar day when they joined.</param>
public sealed record ChallengeJoinedData(
    Guid ChallengeId, Guid UserId, Guid TeamId, string ActivityType, DateOnly StartDate, DateOnly EndDate, int Target, DateOnly JoinedOn);
