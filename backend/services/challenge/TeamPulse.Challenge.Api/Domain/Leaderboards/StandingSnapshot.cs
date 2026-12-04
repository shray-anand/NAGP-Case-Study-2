namespace TeamPulse.Challenges.Domain.Leaderboards;

/// <summary>
/// One team's stored standing in one challenge, as <c>challenge-processor</c> wrote it (data-model.md
/// section 7 <c>TeamStanding.teamId</c>, <c>TeamStanding.participants</c>, <c>TeamStanding.score</c> and
/// <c>TeamStanding.percentComplete</c>). Never shown as is: <see cref="Leaderboard"/> decides what readers see.
/// </summary>
/// <param name="TeamId">The team.</param>
/// <param name="Participants">The team's number of participants, at least 1.</param>
/// <param name="Score">The team's total counted days.</param>
/// <param name="PercentComplete">The team's capped percent complete, 0 to 100.</param>
public sealed record StandingSnapshot(Guid TeamId, int Participants, int Score, int PercentComplete);
