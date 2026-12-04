using TeamPulse.Challenges.Domain.Leaderboards;

namespace TeamPulse.Challenges.Application.Leaderboards.Models;

/// <summary>A challenge's leaderboard as every reader sees it (FR-015 to FR-018). No individual appears.</summary>
/// <param name="ChallengeId">The challenge.</param>
/// <param name="Results"><c>notStarted</c>, <c>live</c>, <c>provisional</c> or <c>final</c>.</param>
/// <param name="FinalOn">The first day on which the standings can no longer change.</param>
/// <param name="Teams">Ranked teams first, then unranked teams without figures.</param>
public sealed record LeaderboardModel(Guid ChallengeId, string Results, DateOnly FinalOn, IReadOnlyList<LeaderboardRow> Teams)
{
    #region Public methods

    /// <summary>The model of <paramref name="leaderboard"/>.</summary>
    /// <param name="leaderboard">The domain policy's result.</param>
    /// <returns>The model.</returns>
    public static LeaderboardModel From(Leaderboard leaderboard)
    {
        ArgumentNullException.ThrowIfNull(leaderboard);
        return new LeaderboardModel(leaderboard.ChallengeId, leaderboard.Results.Value, leaderboard.FinalOn, leaderboard.Teams);
    }

    #endregion
}
