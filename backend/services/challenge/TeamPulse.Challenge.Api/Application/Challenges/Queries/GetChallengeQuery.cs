namespace TeamPulse.Challenges.Application.Challenges.Queries;

/// <summary>Read one challenge: the raw values, validated by <see cref="GetChallengeHandler"/>.</summary>
/// <param name="ChallengeId">The challenge, from the route.</param>
/// <param name="Today">The raw <c>today</c>: the caller's calendar day.</param>
public sealed record GetChallengeQuery(Guid ChallengeId, string? Today);
