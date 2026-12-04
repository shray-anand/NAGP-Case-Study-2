using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Domain.Enrollments.Events;

/// <summary>
/// A member joined a challenge. Published as <c>ChallengeJoined</c> (data-model.md section 14) with every
/// challenge field <c>challenge-processor</c> needs to score the member without reading this service's
/// database (D14). Carries no name or description (FR-032).
/// </summary>
/// <param name="EnrollmentId">The new enrollment.</param>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="UserId">The member's token <c>sub</c>.</param>
/// <param name="TeamId">The member's token <c>team_id</c>.</param>
/// <param name="ActivityType">The challenge's activity type.</param>
/// <param name="StartDate">The challenge's first day.</param>
/// <param name="EndDate">The challenge's last day.</param>
/// <param name="Target">The challenge's target.</param>
/// <param name="JoinedOn">The member's calendar day when they joined.</param>
public sealed record MemberJoined(
    Guid EnrollmentId,
    Guid ChallengeId,
    Guid UserId,
    Guid TeamId,
    ActivityType ActivityType,
    DateOnly StartDate,
    DateOnly EndDate,
    int Target,
    DateOnly JoinedOn) : IDomainEvent;
