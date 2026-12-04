namespace TeamPulse.Challenges.Domain.Leaderboards;

/// <summary>
/// One team's line on a leaderboard, as every reader sees it (FR-015, FR-016). A team below
/// <see cref="Leaderboard.MinimumGroupSize"/> participants is unranked and every figure is null, for every
/// caller, including its own members.
/// </summary>
/// <param name="TeamId">The team.</param>
/// <param name="Ranked">Whether the team has enough participants to be ranked.</param>
/// <param name="Rank">The competition rank (1, 1, 3), or null when unranked.</param>
/// <param name="PercentComplete">The team's percent complete, or null when unranked.</param>
/// <param name="Score">The team's total counted days, or null when unranked.</param>
/// <param name="Participants">The team's number of participants, or null when unranked.</param>
public sealed record LeaderboardRow(Guid TeamId, bool Ranked, int? Rank, int? PercentComplete, int? Score, int? Participants);
