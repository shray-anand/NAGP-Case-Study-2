using TeamPulse.Challenges.Application.Leaderboards.Models;

namespace TeamPulse.Challenges.Api.Leaderboards.Contracts;

/// <summary><c>Leaderboard</c> in the contract: team-level only, no individual (FR-015 to FR-018).</summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="Results"><c>notStarted</c>, <c>live</c>, <c>provisional</c> or <c>final</c>.</param>
/// <param name="FinalOn">The first day on which the standings can no longer change.</param>
/// <param name="Teams">Ranked teams first, then unranked teams.</param>
public sealed record LeaderboardResponse(Guid ChallengeId, string Results, DateOnly FinalOn, IReadOnlyList<TeamStandingResponse> Teams)
{
    #region Public methods

    /// <summary>The response for <paramref name="leaderboard"/>.</summary>
    /// <param name="leaderboard">The use case's model.</param>
    /// <returns>The response.</returns>
    public static LeaderboardResponse From(LeaderboardModel leaderboard)
    {
        ArgumentNullException.ThrowIfNull(leaderboard);
        return new LeaderboardResponse(
            leaderboard.ChallengeId, leaderboard.Results, leaderboard.FinalOn, leaderboard.Teams.Select(TeamStandingResponse.From).ToList());
    }

    #endregion
}
