using System.Net;
using System.Text.Json;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// The privacy matrix (FR-016, FR-017, FR-020, FR-031, SC-005, SC-006, constitution Principle I): member
/// A's progress and badges, read by member B, a manager of A's team and an administrator, give exactly
/// what a member with no data gets; no response from any operation carries a user ID; a team of 2 is
/// suppressed for every role, its own members included; and no operation lists who joined.
/// </summary>
public sealed class PrivacyMatrixTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>Nobody but A reads A's progress: every other reader gets the no-data body, byte for byte.</summary>
    [Fact]
    public async Task Nobody_else_reads_a_members_progress()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var memberA = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, target: 2);
        await factory.SeedProgressAsync(memberA, challenge, [factory.Today]);
        var newcomer = TestMembers.Create(factory);
        var expected = await BodyAsync(newcomer, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/progress");

        foreach (var reader in Readers(memberA, admin))
        {
            Assert.Equal(expected, await BodyAsync(reader, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/progress"));
        }

        Assert.Contains("\"countedDays\":1", await BodyAsync(memberA, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/progress"), StringComparison.Ordinal);
    }

    /// <summary>Nobody but A reads A's badges: every other reader gets the no-data body, byte for byte.</summary>
    [Fact]
    public async Task Nobody_else_reads_a_members_badges()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var memberA = TestMembers.Create(factory);
        await factory.SeedBadgeAsync(memberA, "first-step", factory.Today);
        var expected = await BodyAsync(TestMembers.Create(factory), ChallengeFactory.BadgesPath);

        foreach (var reader in Readers(memberA, admin))
        {
            Assert.Equal(expected, await BodyAsync(reader, ChallengeFactory.BadgesPath));
        }

        Assert.NotEqual(expected, await BodyAsync(memberA, ChallengeFactory.BadgesPath));
    }

    /// <summary>A team of 2 shows no figures to anyone: its own members, another team, a manager, an administrator.</summary>
    [Fact]
    public async Task A_team_of_two_is_suppressed_for_every_role()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var memberA = TestMembers.Create(factory);
        var teammate = TestMembers.TeammateOf(factory, memberA);
        var manager = TestMembers.Create(factory, memberA.TeamId, role: "manager");
        var outsider = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, target: 2);
        await factory.SeedStandingAsync(challenge.Id, memberA.TeamId, 2, participants: 2, score: 3, cappedDays: 3);

        foreach (var reader in new[] { memberA, teammate, manager, outsider, admin })
        {
            using var response = await factory.SendAsync(reader, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/leaderboard?today={factory.DayText(0)}");
            var row = (await ChallengeFactory.AssertMatchesContract(response, "getLeaderboard")).GetProperty("teams")[0];
            Assert.False(row.GetProperty("ranked").GetBoolean());
            foreach (var field in new[] { "rank", "percentComplete", "score", "participants" })
            {
                Assert.Equal(JsonValueKind.Null, row.GetProperty(field).ValueKind);
            }
        }
    }

    /// <summary>
    /// No response from any operation carries a user ID (the caller's or anybody's), and none lists who
    /// joined: after three members join and have progress, no body contains any of their IDs.
    /// </summary>
    [Fact]
    public async Task No_response_carries_a_user_id()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var members = Enumerable.Range(0, 3).Select(_ => TestMembers.Create(factory)).ToList();
        var challenge = await factory.CreateChallengeAsync(admin, target: 2);
        foreach (var member in members)
        {
            using var join = await factory.JoinAsync(member, challenge.Id);
            Assert.Equal(HttpStatusCode.Created, join.StatusCode);
            await factory.SeedProgressAsync(member, challenge, [factory.Today]);
        }

        await factory.SeedStandingAsync(challenge.Id, Guid.NewGuid(), 2, participants: 3, score: 3, cappedDays: 3);
        var ids = members.Select(m => m.UserId).Append(admin.UserId).Select(id => id.ToString()).ToList();
        var reads = new (TestMember Caller, HttpMethod Method, string Path)[]
        {
            (admin, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&pageSize=100"),
            (members[0], HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&joined=true"),
            (members[0], HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}?today={factory.DayText(0)}"),
            (members[0], HttpMethod.Put, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/enrollment?today={factory.DayText(0)}"),
            (members[0], HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/progress"),
            (admin, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/leaderboard?today={factory.DayText(0)}"),
            (members[0], HttpMethod.Get, ChallengeFactory.BadgesPath),
            (admin, HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}"),
        };

        foreach (var (caller, method, path) in reads)
        {
            var body = method == HttpMethod.Post
                ? await BodyAsync(caller, path, method, factory.NewChallengeBody())
                : await BodyAsync(caller, path, method);
            Assert.DoesNotContain(ids, id => body.Contains(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    #endregion

    #region Private methods

    /// <summary>Member B, a manager of A's team, an administrator and a manager of another team.</summary>
    private IEnumerable<TestMember> Readers(TestMember memberA, TestMember admin) =>
    [
        TestMembers.TeammateOf(factory, memberA),
        TestMembers.Create(factory, memberA.TeamId, role: "manager"),
        admin,
        TestMembers.Create(factory, role: "manager", managedTeamId: memberA.TeamId),
    ];

    /// <summary>The raw body of a request as <paramref name="caller"/>.</summary>
    private async Task<string> BodyAsync(TestMember caller, string path, HttpMethod? method = null, object? body = null)
    {
        using var response = await factory.SendAsync(caller, method ?? HttpMethod.Get, path, body);
        Assert.True(response.IsSuccessStatusCode, $"{path}: {(int)response.StatusCode}");
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    #endregion
}
