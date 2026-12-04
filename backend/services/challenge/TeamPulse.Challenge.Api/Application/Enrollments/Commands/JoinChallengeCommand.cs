namespace TeamPulse.Challenges.Application.Enrollments.Commands;

/// <summary>Join a challenge: the raw values, validated by <see cref="JoinChallengeHandler"/>.</summary>
/// <param name="ChallengeId">The challenge, from the route.</param>
/// <param name="Today">The raw <c>today</c>: the member's calendar day, stored as the join date.</param>
public sealed record JoinChallengeCommand(Guid ChallengeId, string? Today);
