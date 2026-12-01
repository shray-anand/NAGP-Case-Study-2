using System.Net;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// Constitution Principle I, FR-021, FR-028 and SC-006: nobody but the owner reads a streak, whatever
/// their role. Another member, a manager of the owner's team and an administrator all get the same
/// answer for the owner's habit as for a habit that doesn't exist, byte for byte, and never see it
/// listed.
/// </summary>
public sealed class StreakPrivacyTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>Every other caller reads the owner's habit exactly as an unknown habit, and the owner still reads it.</summary>
    /// <param name="role">The other caller's role.</param>
    /// <param name="sameTeam">Whether the other caller is on (or, for a manager, manages) the owner's team.</param>
    [Theory]
    [InlineData("employee", true)]
    [InlineData("employee", false)]
    [InlineData("manager", true)]
    [InlineData("manager", false)]
    [InlineData("admin", false)]
    public async Task Another_caller_reads_the_owners_habit_as_no_data(string role, bool sameTeam)
    {
        var owner = TestMembers.Create(factory);
        var habitId = Guid.NewGuid();
        await factory.SeedStreakAsync(owner, habitId, 6, 9, factory.Today);
        var other = sameTeam
            ? TestMembers.Create(factory, owner.TeamId, role, role == "manager" ? owner.TeamId : null)
            : TestMembers.Create(factory, role: role);

        var forOwner = await BodyAsync(owner, TrackingFactory.StreakPath(habitId, factory.DayText(0)));
        var forOther = await BodyAsync(other, TrackingFactory.StreakPath(habitId, factory.DayText(0)));
        var unknownId = Guid.NewGuid();
        var unknown = await BodyAsync(other, TrackingFactory.StreakPath(unknownId, factory.DayText(0)));

        Assert.Contains("\"currentStreak\":6", forOwner, StringComparison.Ordinal);
        Assert.Equal(unknown.Replace(unknownId.ToString(), habitId.ToString(), StringComparison.Ordinal), forOther);
        Assert.Contains("\"currentStreak\":0", forOther, StringComparison.Ordinal);
        Assert.Contains("\"longestStreak\":0", forOther, StringComparison.Ordinal);
    }

    /// <summary>No other caller's list ever holds the owner's habit.</summary>
    [Fact]
    public async Task Nobody_else_lists_the_owners_streak()
    {
        var owner = TestMembers.Create(factory);
        var habitId = Guid.NewGuid();
        await factory.SeedStreakAsync(owner, habitId, 2, 2, factory.Today);
        var others = new[]
        {
            TestMembers.TeammateOf(factory, owner),
            TestMembers.Create(factory, owner.TeamId, "manager", owner.TeamId),
            TestMembers.Create(factory, role: "admin"),
        };

        foreach (var other in others)
        {
            var body = await BodyAsync(other, $"{TrackingFactory.StreaksPath}?today={factory.DayText(0)}");
            Assert.DoesNotContain(habitId.ToString(), body, StringComparison.Ordinal);
        }

        Assert.Contains(habitId.ToString(), await BodyAsync(owner, $"{TrackingFactory.StreaksPath}?today={factory.DayText(0)}"), StringComparison.Ordinal);
    }

    /// <summary>No token, no read.</summary>
    [Fact]
    public async Task An_anonymous_caller_is_refused()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            new Uri(TrackingFactory.StreakPath(Guid.NewGuid(), factory.DayText(0)), UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    #endregion

    #region Private methods

    /// <summary>The <c>200</c> body text of a GET as <paramref name="member"/>.</summary>
    private async Task<string> BodyAsync(TestMember member, string path)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    #endregion
}
