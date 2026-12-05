using System.Globalization;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>Join confirmations and participants (spec US3 scenario 1, FR-017, data-model.md sections 3 and 8).</summary>
/// <param name="factory">The worker.</param>
public sealed class ChallengeJoinedTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>US3 scenario 1: one <c>challenge-joined</c> per member and challenge, with exactly the documented details, and a participant item.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Joining_confirms_once_and_records_the_participant()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var challenge = Guid.NewGuid();
        var team = Guid.NewGuid();
        var start = new DateOnly(2026, 12, 1);
        var end = new DateOnly(2026, 12, 31);

        var joined = await factory.SendAsync(TestEvent.ChallengeJoined(user, challenge, team, start, end), correlationId: "test-join");
        await factory.WaitUntilDrainedAsync();
        await factory.SendAsync(TestEvent.ChallengeJoined(user, challenge, team, start, end), eventId: joined);
        await factory.SendAllAndDrainAsync(TestEvent.ChallengeJoined(user, challenge, team, start, end));

        var entry = Assert.Single(factory.Sink.For("challenge-joined", user));
        Assert.Equal($"challenge-joined:{TestEvent.Id(user)}:{TestEvent.Id(challenge)}", entry.Entry.NotificationId);
        Assert.Equal("test-join", entry.Entry.CorrelationId);
        var details = entry.Document.GetProperty("details");
        Assert.Equal(
            ["activityType", "challengeId", "endDate", "startDate", "target"],
            details.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(TestEvent.Id(challenge), details.GetProperty("challengeId").GetString());
        Assert.Equal("exercise", details.GetProperty("activityType").GetString());
        Assert.Equal("2026-12-01", details.GetProperty("startDate").GetString());
        Assert.Equal("2026-12-31", details.GetProperty("endDate").GetString());
        Assert.Equal(20, details.GetProperty("target").GetInt32());
        Assert.Equal(["applied", "duplicate"], factory.OutcomesOf(joined));

        var participant = await factory.GetItemAsync($"PARTICIPANTS#{TestEvent.Id(challenge)}#{TestEvent.Id(team)}", $"USER#{TestEvent.Id(user)}");
        Assert.NotNull(participant);
        Assert.Equal("2026-12-01", participant["joinedOn"].S);
        Assert.Equal(
            new DateTimeOffset(2027, 1, 30, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            participant["expiresAt"].N);
    }

    /// <summary>FR-017: joining two challenges gives two confirmations.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Each_challenge_is_confirmed_separately()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var team = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 4);

        await factory.SendAllAndDrainAsync(
            TestEvent.ChallengeJoined(user, Guid.NewGuid(), team, day, day.AddDays(6)),
            TestEvent.ChallengeJoined(user, Guid.NewGuid(), team, day, day.AddDays(13)));

        Assert.Equal(2, factory.Sink.For("challenge-joined", user).Count);
    }

    #endregion
}
