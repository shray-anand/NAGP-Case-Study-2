using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Leaderboards;

namespace TeamPulse.Challenges.Tests.Unit;

/// <summary>
/// The leaderboard policy (FR-015, FR-016, FR-018, SC-006, data-model.md section 12): the minimum group
/// size at 2 and 3 participants, competition ranking with ties, the order, the results on each boundary
/// day, the day results become final, and an empty board.
/// </summary>
public sealed class LeaderboardTests
{
    #region Constants and fields

    /// <summary>The day the challenge is created and starts.</summary>
    private static readonly DateOnly Start = new(2026, 12, 3);

    /// <summary>A challenge of 10 days, target 4, starting on <see cref="Start"/>.</summary>
    private static readonly Challenge Challenge = Domain.Challenges.Challenge.Create(
        ChallengeName.Create("January Move"), null, ActivityType.Exercise, Start, Start.AddDays(9), 4, Guid.NewGuid(), Start,
        new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));

    #endregion

    #region Tests

    /// <summary>The minimum group size is 3.</summary>
    [Fact]
    public void The_minimum_group_size_is_three() => Assert.Equal(3, Leaderboard.MinimumGroupSize);

    /// <summary>A team of 2 is unranked with every figure null; a team of 3 is ranked with its figures.</summary>
    [Fact]
    public void Two_participants_are_suppressed_and_three_are_ranked()
    {
        var two = new StandingSnapshot(Guid.NewGuid(), 2, 5, 62);
        var three = new StandingSnapshot(Guid.NewGuid(), 3, 1, 8);

        var board = Leaderboard.Build(Challenge, [two, three], Start);

        Assert.Equal(new LeaderboardRow(three.TeamId, true, 1, 8, 1, 3), board.Teams[0]);
        Assert.Equal(new LeaderboardRow(two.TeamId, false, null, null, null, null), board.Teams[1]);
    }

    /// <summary>Equal percentages share a rank and the next rank skips (1, 1, 3); ties are ordered by team ID.</summary>
    [Fact]
    public void Ties_share_a_rank_and_the_next_rank_skips()
    {
        var teams = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).Order().ToList();
        var standings = new[]
        {
            new StandingSnapshot(teams[2], 3, 6, 50),
            new StandingSnapshot(teams[0], 4, 8, 50),
            new StandingSnapshot(teams[1], 5, 4, 20),
        };

        var board = Leaderboard.Build(Challenge, standings, Start);

        var first = new[] { teams[0], teams[2] }.OrderBy(t => t.ToString("D"), StringComparer.Ordinal).ToList();
        Assert.Equal([first[0], first[1], teams[1]], board.Teams.Select(t => t.TeamId));
        Assert.Equal([1, 1, 3], board.Teams.Select(t => t.Rank));
    }

    /// <summary>Ranked teams by percent descending come first; unranked teams follow, ordered by team ID.</summary>
    [Fact]
    public void Ranked_come_first_then_unranked_by_team_id()
    {
        var unrankedA = new StandingSnapshot(Guid.NewGuid(), 1, 9, 100);
        var unrankedB = new StandingSnapshot(Guid.NewGuid(), 2, 0, 0);
        var low = new StandingSnapshot(Guid.NewGuid(), 3, 1, 8);
        var high = new StandingSnapshot(Guid.NewGuid(), 6, 20, 75);

        var board = Leaderboard.Build(Challenge, [unrankedA, low, unrankedB, high], Start);

        var unranked = new[] { unrankedA.TeamId, unrankedB.TeamId }.OrderBy(t => t.ToString("D"), StringComparer.Ordinal);
        Assert.Equal([high.TeamId, low.TeamId, .. unranked], board.Teams.Select(t => t.TeamId));
        Assert.Equal([true, true, false, false], board.Teams.Select(t => t.Ranked));
    }

    /// <summary>
    /// FR-018: not started before the start, live while active, provisional from the day after the end to
    /// <c>endDate + 9</c>, final from <c>endDate + 10</c>.
    /// </summary>
    [Fact]
    public void Results_follow_the_calendar()
    {
        var end = Challenge.EndDate;

        Assert.Equal(LeaderboardResults.NotStarted, Leaderboard.Build(Challenge, [], Start.AddDays(-1)).Results);
        Assert.Equal(LeaderboardResults.Live, Leaderboard.Build(Challenge, [], Start).Results);
        Assert.Equal(LeaderboardResults.Live, Leaderboard.Build(Challenge, [], end).Results);
        Assert.Equal(LeaderboardResults.Provisional, Leaderboard.Build(Challenge, [], end.AddDays(1)).Results);
        Assert.Equal(LeaderboardResults.Provisional, Leaderboard.Build(Challenge, [], end.AddDays(9)).Results);
        Assert.Equal(LeaderboardResults.Final, Leaderboard.Build(Challenge, [], end.AddDays(10)).Results);
    }

    /// <summary><c>finalOn</c> is the end date plus 10.</summary>
    [Fact]
    public void Final_on_is_ten_days_after_the_end()
    {
        Assert.Equal(Challenge.EndDate.AddDays(10), Leaderboard.Build(Challenge, [], Start).FinalOn);
    }

    /// <summary>A challenge nobody joined has an empty board.</summary>
    [Fact]
    public void An_empty_board_has_no_teams()
    {
        var board = Leaderboard.Build(Challenge, [], Start);

        Assert.Empty(board.Teams);
        Assert.Equal(Challenge.Id, board.ChallengeId);
    }

    #endregion
}
