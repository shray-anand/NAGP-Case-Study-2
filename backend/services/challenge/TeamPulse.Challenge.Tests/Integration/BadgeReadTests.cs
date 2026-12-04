using System.Net;
using System.Text.Json;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// <c>getMyBadges</c> (US4, FR-022, FR-024): every catalog badge in order, with <c>earnedOn</c> from the
/// caller's seeded awards, and none earned for a new member.
/// </summary>
public sealed class BadgeReadTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>The caller's awards carry their dates; the rest are null.</summary>
    [Fact]
    public async Task Earned_badges_carry_their_dates()
    {
        var member = TestMembers.Create(factory);
        await factory.SeedBadgeAsync(member, "first-step", factory.Today.AddDays(-1));
        await factory.SeedBadgeAsync(member, "challenge-finisher", factory.Today);

        var badges = await ReadAsync(member);

        Assert.Equal(["first-step", "one-week-strong", "thirty-day-habit", "goal-achieved", "challenge-finisher"], badges.Select(b => b.GetProperty("badgeId").GetString()));
        Assert.Equal(factory.DayText(-1), badges[0].GetProperty("earnedOn").GetString());
        Assert.Equal(factory.DayText(0), badges[4].GetProperty("earnedOn").GetString());
        Assert.All(badges[1..4], b => Assert.Equal(JsonValueKind.Null, b.GetProperty("earnedOn").ValueKind));
        Assert.Equal("First step", badges[0].GetProperty("name").GetString());
        Assert.False(string.IsNullOrEmpty(badges[0].GetProperty("description").GetString()));
    }

    /// <summary>A new member sees every badge, none earned.</summary>
    [Fact]
    public async Task A_new_member_has_none_earned()
    {
        var badges = await ReadAsync(TestMembers.Create(factory));

        Assert.Equal(5, badges.Count);
        Assert.All(badges, b => Assert.Equal(JsonValueKind.Null, b.GetProperty("earnedOn").ValueKind));
    }

    #endregion

    #region Private methods

    /// <summary>Reads the collection as <paramref name="member"/>, checked against the contract.</summary>
    private async Task<List<JsonElement>> ReadAsync(TestMember member)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, ChallengeFactory.BadgesPath);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ChallengeFactory.AssertMatchesContract(response, "getMyBadges");
        return body.GetProperty("badges").EnumerateArray().ToList();
    }

    #endregion
}
