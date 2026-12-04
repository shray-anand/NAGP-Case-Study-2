namespace TeamPulse.Challenges.Application.Leaderboards.Queries;

/// <summary>Read a challenge's leaderboard: the raw values, validated by <see cref="GetLeaderboardHandler"/>.</summary>
/// <param name="ChallengeId">The challenge, from the route.</param>
/// <param name="Today">The raw <c>today</c>: the reader's calendar day.</param>
public sealed record GetLeaderboardQuery(Guid ChallengeId, string? Today);
