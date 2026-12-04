using System.Net;
using System.Text.Json;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// <c>getLeaderboard</c> (US3, FR-015 to FR-018): seeded standings through the service's policy, the
/// results and <c>finalOn</c>, an empty board, <c>404</c> for an unknown challenge and <c>400</c> for a bad
/// <c>today</c>.
/// </summary>
public sealed class LeaderboardReadTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>Ranked teams with their figures, ties sharing a rank, then an unranked team with nulls.</summary>
    [Fact]
    public async Task The_policy_is_applied_to_the_stored_standings()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, days: 30, target: 2);
        var teams = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
        await factory.SeedStandingAsync(challenge.Id, teams[0], 2, participants: 3, score: 1, cappedDays: 1);
        await factory.SeedStandingAsync(challenge.Id, teams[1], 2, participants: 4, score: 9, cappedDays: 5);
        await factory.SeedStandingAsync(challenge.Id, teams[2], 2, participants: 2, score: 4, cappedDays: 4);

        var board = await ReadAsync(member, challenge.Id);

        Assert.Equal("live", board.GetProperty("results").GetString());
        Assert.Equal(ChallengeFactory.Text(challenge.EndDate.AddDays(10)), board.GetProperty("finalOn").GetString());
        var rows = board.GetProperty("teams").EnumerateArray().ToList();
        Assert.Equal([teams[1], teams[0], teams[2]], rows.Select(r => r.GetProperty("teamId").GetGuid()));
        Assert.Equal(1, rows[0].GetProperty("rank").GetInt32());
        Assert.Equal(62, rows[0].GetProperty("percentComplete").GetInt32());
        Assert.Equal(9, rows[0].GetProperty("score").GetInt32());
        Assert.Equal(4, rows[0].GetProperty("participants").GetInt32());
        Assert.Equal(16, rows[1].GetProperty("percentComplete").GetInt32());
        Assert.False(rows[2].GetProperty("ranked").GetBoolean());
        foreach (var field in new[] { "rank", "percentComplete", "score", "participants" })
        {
            Assert.Equal(JsonValueKind.Null, rows[2].GetProperty(field).ValueKind);
        }
    }

    /// <summary>A challenge nobody has joined has an empty board; an upcoming one says it hasn't started.</summary>
    [Fact]
    public async Task An_empty_upcoming_board()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var challenge = await factory.CreateChallengeAsync(admin, startInDays: 4);

        var board = await ReadAsync(admin, challenge.Id);

        Assert.Equal(0, board.GetProperty("teams").GetArrayLength());
        Assert.Equal("notStarted", board.GetProperty("results").GetString());
    }

    /// <summary>After the end the results are provisional, from <c>endDate + 10</c> final.</summary>
    [Fact]
    public async Task Results_become_provisional_then_final()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var challenge = await factory.CreateChallengeAsync(admin, days: 3, target: 1);
        var offsets = new[] { (Days: 3, Results: "provisional"), (Days: 11, Results: "provisional"), (Days: 12, Results: "final") };

        foreach (var (days, results) in offsets)
        {
            factory.Clock.ShiftDays(days);
            try
            {
                Assert.Equal(results, (await ReadAsync(admin, challenge.Id)).GetProperty("results").GetString());
            }
            finally
            {
                factory.Clock.ShiftDays(0);
            }
        }
    }

    /// <summary>An unknown challenge is <c>404</c>; a bad <c>today</c> is <c>400</c>.</summary>
    [Fact]
    public async Task Unknown_challenge_and_bad_today()
    {
        var member = TestMembers.Create(factory);
        var admin = TestMembers.Create(factory, role: "admin");
        var challenge = await factory.CreateChallengeAsync(admin);

        using var unknown = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{Guid.NewGuid()}/leaderboard?today={factory.DayText(0)}");
        using var bad = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/leaderboard?today={factory.DayText(5)}");

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        await ChallengeFactory.AssertMatchesContract(unknown, "getLeaderboard");
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.True((await ChallengeFactory.AssertMatchesContract(bad, "getLeaderboard")).GetProperty("errors").TryGetProperty("today", out _));
    }

    #endregion

    #region Private methods

    /// <summary>Reads the leaderboard as <paramref name="member"/> on the service's today, checked against the contract.</summary>
    private async Task<JsonElement> ReadAsync(TestMember member, Guid challengeId)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challengeId}/leaderboard?today={factory.DayText(0)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ChallengeFactory.AssertMatchesContract(response, "getLeaderboard");
    }

    #endregion
}
