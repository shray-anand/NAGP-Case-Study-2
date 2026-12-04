using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// Joining (US2, FR-005, research R2): <c>201</c> with the enrollment, a repeat <c>200</c> with the same body
/// and no second row or event, <c>404</c> for an unknown challenge, <c>409</c> after the last day to join,
/// <c>400</c> for a bad <c>today</c>, and <c>joined</c>/<c>canJoin</c> for the caller only.
/// </summary>
public sealed class JoinChallengeTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>A first join is <c>201</c> with the caller's enrollment; a second is <c>200</c> with the same body and nothing new.</summary>
    [Fact]
    public async Task Joining_twice_is_the_same_as_once()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin);

        using var first = await factory.JoinAsync(member, challenge.Id);
        var firstBody = await ChallengeFactory.AssertMatchesContract(first, "joinChallenge");
        await factory.Bus.WaitForAsync(
            all => all.Any(e => e.DetailType == "ChallengeJoined" && e.Detail.Contains(challenge.Id.ToString(), StringComparison.Ordinal)),
            TimeSpan.FromSeconds(10));
        using var second = await factory.JoinAsync(member, challenge.Id);
        var secondBody = await ChallengeFactory.AssertMatchesContract(second, "joinChallenge");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(challenge.Id, firstBody.GetProperty("challengeId").GetGuid());
        Assert.Equal(factory.DayText(0), firstBody.GetProperty("joinedOn").GetString());
        Assert.Equal(firstBody.GetRawText(), secondBody.GetRawText());
        Assert.Equal(1, await factory.WithDbAsync(db => db.Enrollments.CountAsync(e => e.ChallengeId == challenge.Id, TestContext.Current.CancellationToken)));
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Single(factory.Bus.Entries, e => e.DetailType == "ChallengeJoined" && e.Detail.Contains(challenge.Id.ToString(), StringComparison.Ordinal));
        Assert.Single(factory.Logs.Entries, e => e.EventId.Name == "challenge_joined" && Equals(e["challengeId"], challenge.Id));
    }

    /// <summary>Two joins by one member at once: one <c>201</c>, one <c>200</c>, one row.</summary>
    [Fact]
    public async Task Concurrent_joins_by_one_member_make_one_enrollment()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => factory.JoinAsync(member, challenge.Id)));
        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
            Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.OK }));
            Assert.Equal(1, await factory.WithDbAsync(db => db.Enrollments.CountAsync(e => e.ChallengeId == challenge.Id, TestContext.Current.CancellationToken)));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>An unknown challenge is <c>404</c>, logged as <c>challenge_join_refused</c> with reason <c>not_found</c>.</summary>
    [Fact]
    public async Task An_unknown_challenge_is_404()
    {
        var member = TestMembers.Create(factory);
        var id = Guid.NewGuid();

        using var response = await factory.JoinAsync(member, id);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        await ChallengeFactory.AssertMatchesContract(response, "joinChallenge");
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "challenge_join_refused" && Equals(e["challengeId"], id) && Equals(e["reason"], "not_found"));
    }

    /// <summary>FR-005, clarification Q3: after the last day to join, <c>409</c> with the readable detail and nothing stored.</summary>
    [Fact]
    public async Task Joining_after_the_last_day_is_409()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, startInDays: 0, days: 10, target: 3);

        HttpResponseMessage response;
        factory.Clock.ShiftDays(challenge.LastDayToJoin.DayNumber - factory.Today.DayNumber + 1);
        try
        {
            response = await factory.JoinAsync(member, challenge.Id);
        }
        finally
        {
            factory.Clock.ShiftDays(0);
        }

        using (response)
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var problem = await ChallengeFactory.AssertMatchesContract(response, "joinChallenge");
            Assert.Equal("The target can no longer be reached in the days left.", problem.GetProperty("detail").GetString());
        }

        Assert.False(await factory.WithDbAsync(db => db.Enrollments.AnyAsync(e => e.ChallengeId == challenge.Id, TestContext.Current.CancellationToken)));
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "challenge_join_refused" && Equals(e["challengeId"], challenge.Id) && Equals(e["reason"], "closed"));
    }

    /// <summary>Joining on the last day to join itself succeeds.</summary>
    [Fact]
    public async Task Joining_on_the_last_day_succeeds()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var challenge = await factory.CreateChallengeAsync(admin, startInDays: 0, days: 10, target: 3);

        HttpResponseMessage response;
        factory.Clock.ShiftDays(challenge.LastDayToJoin.DayNumber - factory.Today.DayNumber);
        try
        {
            response = await factory.JoinAsync(member, challenge.Id);
        }
        finally
        {
            factory.Clock.ShiftDays(0);
        }

        using (response)
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            Assert.Equal(ChallengeFactory.Text(challenge.LastDayToJoin), (await ChallengeFactory.ReadAsync<JsonElement>(response)).GetProperty("joinedOn").GetString());
        }
    }

    /// <summary>After joining, read and list show <c>joined: true</c> and <c>canJoin: false</c> to the caller only.</summary>
    [Fact]
    public async Task Joined_is_the_callers_own()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var other = TestMembers.TeammateOf(factory, member);
        var challenge = await factory.CreateChallengeAsync(admin);
        using var join = await factory.JoinAsync(member, challenge.Id);

        var mine = await GetAsync(member, challenge.Id);
        var theirs = await GetAsync(other, challenge.Id);
        using var list = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}&pageSize=100");
        var listed = (await ChallengeFactory.AssertMatchesContract(list, "listChallenges")).GetProperty("items")
            .EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == challenge.Id);

        Assert.True(mine.Joined);
        Assert.False(mine.CanJoin);
        Assert.False(theirs.Joined);
        Assert.True(theirs.CanJoin);
        Assert.True(listed.GetProperty("joined").GetBoolean());
        Assert.False(listed.GetProperty("canJoin").GetBoolean());
    }

    #endregion

    #region Private methods

    /// <summary>Reads a challenge as <paramref name="member"/>.</summary>
    private async Task<ChallengeDto> GetAsync(TestMember member, Guid challengeId)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{challengeId}?today={factory.DayText(0)}");
        await ChallengeFactory.AssertMatchesContract(response, "getChallenge");
        return await ChallengeFactory.ReadAsync<ChallengeDto>(response);
    }

    #endregion
}
