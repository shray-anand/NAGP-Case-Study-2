using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The daily reminder run (spec US1 scenarios 1–6, FR-011 to FR-013, research R6). Each test uses a
/// worker with its own table and queue, because a run reads every habit record.
/// </summary>
/// <param name="dynamo">The assembly's DynamoDB Local container.</param>
/// <param name="queues">The assembly's ElasticMQ container.</param>
public sealed class ReminderRunTests(DynamoDbContainerFixture dynamo, ElasticMqContainerFixture queues)
{
    #region Tests

    /// <summary>
    /// US1 scenarios 1–4: done, missed, archived, completed and later habits aren't open; one
    /// reminder per member with open habits, keyed by member and day, listing them sorted.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task One_run_reminds_each_member_once_of_exactly_the_open_habits()
    {
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues);
        factory.Start();
        var day = Today(factory);
        var created = At(day.AddDays(-3));
        var open = Guid.NewGuid();
        var settled = Guid.NewGuid();
        var other = Guid.NewGuid();
        Guid[] openHabits = [Guid.NewGuid(), Guid.NewGuid()];
        var done = Guid.NewGuid();
        var missed = Guid.NewGuid();
        var archived = Guid.NewGuid();
        var completed = Guid.NewGuid();
        var later = Guid.NewGuid();
        var otherHabit = Guid.NewGuid();

        foreach (var (user, habit) in new[]
        {
            (open, openHabits[0]), (open, openHabits[1]), (open, done), (open, archived),
            (settled, missed), (settled, completed), (other, otherHabit),
        })
        {
            await factory.SendAsync(TestEvent.HabitCreated(user, habit, "exercise"), occurredAt: created);
        }

        await factory.SendAsync(TestEvent.HabitCreated(open, later, "sleep"), occurredAt: At(day.AddDays(1)));
        await factory.SendAllAndDrainAsync(
            TestEvent.ActivityLogged(open, done, day, "done"),
            TestEvent.ActivityLogged(settled, missed, day, "missed"),
            TestEvent.ActivityLogged(other, otherHabit, day.AddDays(-1), "done"),
            TestEvent.HabitArchived(open, archived),
            TestEvent.HabitCompleted(settled, completed));

        var run = await factory.SendAsync(TestEvent.ReminderDue(day));
        await factory.WaitUntilDrainedAsync();

        Assert.Empty(factory.Sink.For("reminder", settled));
        var reminder = Assert.Single(factory.Sink.For("reminder", open));
        Assert.Equal($"reminder:{TestEvent.Id(open)}:{TestEvent.Date(day)}", reminder.Entry.NotificationId);
        Assert.Equal(TestEvent.Date(day), reminder.Document.GetProperty("about").GetString());
        Assert.Equal(TestEvent.Id(run), reminder.Document.GetProperty("eventId").GetString());
        var listed = reminder.Document.GetProperty("details").GetProperty("openHabits").EnumerateArray().ToList();
        Assert.Equal(
            openHabits.Select(TestEvent.Id).Order(StringComparer.Ordinal),
            listed.Select(h => h.GetProperty("habitId").GetString()));
        Assert.All(listed, h => Assert.Equal("exercise", h.GetProperty("activityType").GetString()));

        // Logged the day before doesn't count for the run's day.
        Assert.Single(factory.Sink.For("reminder", other));
        Assert.Equal(["applied"], factory.OutcomesOf(run));
    }

    /// <summary>US1 scenario 5, FR-013: the same run redelivered, and a second run for the day, remind nobody again.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Repeated_runs_for_a_day_remind_nobody_twice()
    {
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues);
        factory.Start();
        var day = Today(factory);
        var users = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
        await factory.SendAllAndDrainAsync([.. users.Select(u => TestEvent.HabitCreated(u, Guid.NewGuid()))]);

        var first = await factory.SendAsync(TestEvent.ReminderDue(day));
        await factory.WaitUntilDrainedAsync();
        await factory.SendAsync(TestEvent.ReminderDue(day), eventId: first);
        var second = await factory.SendAsync(TestEvent.ReminderDue(day));
        await factory.WaitUntilDrainedAsync();

        Assert.All(users, u => Assert.Single(factory.Sink.For("reminder", u)));
        Assert.Equal(["applied", "unchanged"], factory.OutcomesOf(first));
        Assert.Equal(["unchanged"], factory.OutcomesOf(second));
        var counts = factory.Logs.WithEvent("reminder_run_completed").Select(l => ((int?)l["reminded"], (int?)l["alreadyReminded"])).ToList();
        Assert.Equal([(3, 0), (0, 3), (0, 3)], counts);
    }

    /// <summary>Data-model.md section 7: a run more than 7 days old is stale; 7 days old and future days still deliver.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Old_runs_are_stale_while_recent_and_future_runs_deliver()
    {
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues);
        factory.Start();
        var today = Today(factory);
        var user = Guid.NewGuid();
        await factory.SendAsync(TestEvent.HabitCreated(user, Guid.NewGuid()), occurredAt: At(today.AddDays(-10)));
        await factory.WaitUntilDrainedAsync();

        var tooOld = await factory.SendAsync(TestEvent.ReminderDue(today.AddDays(-8)));
        var oldest = await factory.SendAsync(TestEvent.ReminderDue(today.AddDays(-7)));
        var future = await factory.SendAsync(TestEvent.ReminderDue(today.AddDays(2)));
        await factory.WaitUntilDrainedAsync();

        Assert.Equal(["stale"], factory.OutcomesOf(tooOld));
        Assert.Equal(["applied"], factory.OutcomesOf(oldest));
        Assert.Equal(["applied"], factory.OutcomesOf(future));
        Assert.Equal(
            [TestEvent.Date(today.AddDays(-7)), TestEvent.Date(today.AddDays(2))],
            factory.Sink.For("reminder", user).Select(e => TestEvent.Date(e.Entry.About)).Order(StringComparer.Ordinal));
    }

    /// <summary>Research R6: 50 members are each reminded once, with at most 8 deliveries in flight.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Fifty_members_are_reminded_with_bounded_concurrency()
    {
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues);
        factory.Start();
        var day = Today(factory);
        var users = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).ToList();
        await factory.SendAllAndDrainAsync([.. users.Select(u => TestEvent.HabitCreated(u, Guid.NewGuid()))]);
        factory.Sink.WriteDelay = TimeSpan.FromMilliseconds(50);

        var run = await factory.SendAsync(TestEvent.ReminderDue(day));
        await factory.WaitUntilDrainedAsync(TimeSpan.FromSeconds(60));

        Assert.All(users, u => Assert.Single(factory.Sink.For("reminder", u)));
        Assert.InRange(factory.Sink.MaxConcurrentWrites, 2, 8);
        Assert.Equal(["applied"], factory.OutcomesOf(run));
    }

    /// <summary>Research R6, R7: an outage half-way fails the run retryably, and the retry reminds only the members not yet reminded.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_run_that_fails_half_way_resumes_without_repeats()
    {
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues);
        factory.Start();
        var day = Today(factory);
        var users = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid()).OrderBy(TestEvent.Id, StringComparer.Ordinal).ToList();
        await factory.SendAllAndDrainAsync([.. users.Select(u => TestEvent.HabitCreated(u, Guid.NewGuid()))]);

        // The plan runs in member order, so the last five fail after at least eight were reminded.
        var failing = users.TakeLast(5).ToHashSet();
        factory.Sink.FailWhen = entry => failing.Contains(entry.UserId);

        var run = await factory.SendAsync(TestEvent.ReminderDue(day));
        await NotificationWorkerFactory.WaitForAsync(
            () => factory.Logs.WithEvent("event_processing_failed").Any(l => Equals(l["eventId"], run)), what: "the run to fail");
        Assert.Empty(factory.Logs.WithEvent("reminder_run_completed"));
        var failed = factory.Logs.WithEvent("event_processing_failed").First(l => Equals(l["eventId"], run));
        Assert.Equal("sink_failed", failed["errorKind"]);
        var remindedFirst = factory.Sink.Entries.Count;
        Assert.InRange(remindedFirst, 8, 15);

        factory.Sink.FailWhen = null;
        await factory.WaitUntilDrainedAsync();

        Assert.All(users, u => Assert.Single(factory.Sink.For("reminder", u)));
        var completed = Assert.Single(factory.Logs.WithEvent("reminder_run_completed"));
        Assert.Equal(20, completed["members"]);
        Assert.Equal(20 - remindedFirst, completed["reminded"]);
        Assert.Equal(remindedFirst, completed["alreadyReminded"]);
        Assert.Equal(["applied"], factory.OutcomesOf(run));
    }

    /// <summary>FR-024: <c>reminder_run_completed</c> carries the day, counts and correlation only, never a member or habit.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task The_run_log_carries_counts_only()
    {
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues);
        factory.Start();
        var day = Today(factory);
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        await factory.SendAllAndDrainAsync(TestEvent.HabitCreated(user, habit));

        await factory.SendAsync(TestEvent.ReminderDue(day), correlationId: "test-run-log");
        await factory.WaitUntilDrainedAsync();

        var log = Assert.Single(factory.Logs.WithEvent("reminder_run_completed"));
        Assert.Equal(
            ["alreadyReminded", "correlationId", "day", "durationMs", "members", "reminded"],
            log.State.Select(p => p.Key).Where(k => !k.StartsWith('{')).Order(StringComparer.Ordinal));
        Assert.Equal(TestEvent.Date(day), log["day"]);
        Assert.Equal("test-run-log", log["correlationId"]);
        Assert.DoesNotContain(TestEvent.Id(user), log.AllText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestEvent.Id(habit), log.AllText, StringComparison.OrdinalIgnoreCase);
    }

    #endregion

    #region Private methods

    /// <summary>The worker's UTC date.</summary>
    private static DateOnly Today(NotificationWorkerFactory factory) => DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime);

    /// <summary>Noon UTC on <paramref name="day"/>, as a habit's creation time.</summary>
    private static DateTimeOffset At(DateOnly day) => new(day.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    #endregion
}
