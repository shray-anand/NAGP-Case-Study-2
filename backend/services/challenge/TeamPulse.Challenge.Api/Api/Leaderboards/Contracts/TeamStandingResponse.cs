using TeamPulse.Challenges.Domain.Leaderboards;

namespace TeamPulse.Challenges.Api.Leaderboards.Contracts;

/// <summary>
/// <c>TeamStanding</c> in the contract. When <paramref name="Ranked"/> is false every figure is null
/// (FR-016); the nulls are written, never left out, so every row has the same shape.
/// </summary>
/// <param name="TeamId">The team.</param>
/// <param name="Ranked">Whether the team has at least 3 participants.</param>
/// <param name="Rank">The competition rank, or null.</param>
/// <param name="PercentComplete">The team's percent complete, or null.</param>
/// <param name="Score">The team's total counted days, or null.</param>
/// <param name="Participants">The team's number of participants, or null.</param>
public sealed record TeamStandingResponse(Guid TeamId, bool Ranked, int? Rank, int? PercentComplete, int? Score, int? Participants)
{
    #region Public methods

    /// <summary>The response for <paramref name="row"/>.</summary>
    /// <param name="row">The policy's row.</param>
    /// <returns>The response.</returns>
    public static TeamStandingResponse From(LeaderboardRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new TeamStandingResponse(row.TeamId, row.Ranked, row.Rank, row.PercentComplete, row.Score, row.Participants);
    }

    #endregion
}
