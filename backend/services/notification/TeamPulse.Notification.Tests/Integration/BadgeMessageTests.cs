namespace TeamPulse.Notification.Tests.Integration;

/// <summary>Badge messages (spec US2 scenario 4, FR-015).</summary>
/// <param name="factory">The worker.</param>
public sealed class BadgeMessageTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>US2 scenario 4: a redelivered or republished <c>BadgeAwarded</c> delivers one entry, with the badge's slug only.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Each_badge_is_announced_once()
    {
        factory.Start();
        var user = Guid.NewGuid();

        var first = await factory.SendAsync(TestEvent.BadgeAwarded(user, "first-step"), correlationId: "test-badge");
        await factory.WaitUntilDrainedAsync();
        await factory.SendAsync(TestEvent.BadgeAwarded(user, "first-step"), eventId: first);
        var again = await factory.SendAsync(TestEvent.BadgeAwarded(user, "first-step"));
        await factory.WaitUntilDrainedAsync();

        var entry = Assert.Single(factory.Sink.For("badge-awarded", user));
        Assert.Equal($"badge-awarded:{TestEvent.Id(user)}:first-step", entry.Entry.NotificationId);
        Assert.Equal("test-badge", entry.Entry.CorrelationId);
        Assert.Equal(first, entry.Entry.EventId);
        Assert.Equal(["badgeId"], entry.Document.GetProperty("details").EnumerateObject().Select(p => p.Name));
        Assert.Equal("first-step", entry.Document.GetProperty("details").GetProperty("badgeId").GetString());
        Assert.Equal(["applied", "duplicate"], factory.OutcomesOf(first));
        Assert.Equal(["duplicate"], factory.OutcomesOf(again));
    }

    /// <summary>FR-015: different badges are separate notifications, for a member the worker knows nothing else about.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Different_badges_are_separate_notifications()
    {
        factory.Start();
        var user = Guid.NewGuid();

        await factory.SendAllAndDrainAsync(TestEvent.BadgeAwarded(user, "first-step"), TestEvent.BadgeAwarded(user, "streak-7"));

        Assert.Equal(
            ["first-step", "streak-7"],
            factory.Sink.For("badge-awarded", user)
                .Select(e => e.Document.GetProperty("details").GetProperty("badgeId").GetString())
                .Order(StringComparer.Ordinal));
    }

    #endregion
}
