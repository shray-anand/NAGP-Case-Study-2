using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Application.Challenges.Models;

/// <summary>The validated filters of the challenge list (research R4, data-model.md section 13).</summary>
/// <param name="Today">The caller's calendar day, which the statuses are judged on.</param>
/// <param name="Statuses">The statuses to list; empty for every status.</param>
/// <param name="ActivityType">The activity type; null for every type.</param>
/// <param name="From">Keep challenges ending on or after this day; null for no lower bound.</param>
/// <param name="To">Keep challenges starting on or before this day; null for no upper bound.</param>
/// <param name="Joined">True for the caller's joined challenges, false for the others, null for both.</param>
public sealed record ChallengeListFilter(
    DateOnly Today, IReadOnlyList<ChallengeStatus> Statuses, ActivityType? ActivityType, DateOnly? From, DateOnly? To, bool? Joined);
