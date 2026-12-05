namespace TeamPulse.Notification.Tests.Integration;

/// <summary>Streak milestones (spec US2 scenarios 1–3, FR-014, FR-016).</summary>
/// <param name="factory">The worker.</param>
public sealed class StreakMilestoneTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>US2 scenario 1: reaching 3 days delivers one <c>streak-milestone</c> to the owner, with the habit's activity type.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Reaching_a_milestone_notifies_the_owner_once()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        await factory.SendAllAndDrainAsync(TestEvent.HabitCreated(user, habit, "mindfulness"), TestEvent.StreakUpdated(user, habit, 2));
        Assert.Empty(factory.Sink.For("streak-milestone", user));

        var reached = await factory.SendAsync(TestEvent.StreakUpdated(user, habit, 3), correlationId: "test-streak-3");
        await factory.WaitUntilDrainedAsync();
        await factory.SendAsync(TestEvent.StreakUpdated(user, habit, 3), eventId: reached);
        await factory.SendAllAndDrainAsync(TestEvent.StreakUpdated(user, habit, 4));

        var entry = Assert.Single(factory.Sink.For("streak-milestone", user));
        Assert.Equal($"streak-milestone:{TestEvent.Id(habit)}:3", entry.Entry.NotificationId);
        Assert.Equal("test-streak-3", entry.Entry.CorrelationId);
        var details = entry.Document.GetProperty("details");
        Assert.Equal(TestEvent.Id(habit), details.GetProperty("habitId").GetString());
        Assert.Equal(3, details.GetProperty("milestone").GetInt32());
        Assert.Equal("mindfulness", details.GetProperty("activityType").GetString());
        Assert.Equal(["applied", "duplicate"], factory.OutcomesOf(reached));
    }

    /// <summary>Research R8: without a habit record the milestone is still delivered, without <c>activityType</c>.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task An_unknown_habit_still_gets_its_milestone()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();

        await factory.SendAllAndDrainAsync(TestEvent.StreakUpdated(user, habit, 7));

        var entry = Assert.Single(factory.Sink.For("streak-milestone", user));
        Assert.False(entry.Document.GetProperty("details").TryGetProperty("activityType", out _));
    }

    /// <summary>US2 scenario 2: a jump announces only the highest milestone reached, and the skipped ones never come.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_jump_announces_only_the_highest_milestone()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();

        await factory.SendAllAndDrainAsync(TestEvent.StreakUpdated(user, habit, 15));
        await factory.SendAllAndDrainAsync(TestEvent.StreakUpdated(user, habit, 3), TestEvent.StreakUpdated(user, habit, 7));
        await factory.SendAllAndDrainAsync(TestEvent.StreakUpdated(user, habit, 30));

        Assert.Equal(
            [$"streak-milestone:{TestEvent.Id(habit)}:14", $"streak-milestone:{TestEvent.Id(habit)}:30"],
            factory.Sink.For("streak-milestone", user).Select(e => e.Entry.NotificationId));
    }

    /// <summary>US2 scenario 3, FR-016: 0 and values below the first milestone write nothing at all.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Below_the_first_milestone_nothing_is_written()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();

        var ids = new List<Guid>();
        foreach (var streak in new[] { 0, 1, 2 })
        {
            ids.Add(await factory.SendAsync(TestEvent.StreakUpdated(user, habit, streak, longest: 5)));
        }

        await factory.WaitUntilDrainedAsync();

        Assert.DoesNotContain(factory.Sink.Entries, e => e.Entry.UserId == user);
        Assert.Null(await factory.GetItemAsync($"MILESTONE#streak#{TestEvent.Id(habit)}", "MILESTONE"));
        Assert.All(ids, id => Assert.Equal(["unchanged"], factory.OutcomesOf(id)));
    }

    #endregion
}
