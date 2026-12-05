using System.Globalization;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The reminder projection (data-model.md sections 1 and 2, research R6): any order of the habit
/// events ends in the same record, a closed habit never comes back, and a log before its habit's
/// creation still counts. None of these events writes an entry (FR-016).
/// </summary>
/// <param name="factory">The worker.</param>
public sealed class ProjectionOrderTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Constants and fields

    /// <summary>Every order of creation, archive, completion and repeats that the test runs.</summary>
    public static readonly TheoryData<string> Orders =
    [
        "created",
        "created,created",
        "created,archived",
        "archived,created",
        "created,completed",
        "completed,created",
        "archived,created,completed,created",
        "completed,completed,created",
        "created,archived,archived",
    ];

    #endregion

    #region Tests

    /// <summary>Data-model.md section 1: any order ends active only without a close; inactive wins for good, with its expiry.</summary>
    /// <param name="order">The events, comma-separated, sent one at a time.</param>
    /// <returns>A task that completes when the test has run.</returns>
    [Theory]
    [MemberData(nameof(Orders))]
    public async Task Any_order_ends_in_the_same_record(string order)
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        var createdAt = new DateTimeOffset(2026, 11, 20, 23, 30, 0, TimeSpan.FromHours(-3));
        var steps = order.Split(',');
        foreach (var step in steps)
        {
            var testEvent = step switch
            {
                "created" => TestEvent.HabitCreated(user, habit, "sleep"),
                "archived" => TestEvent.HabitArchived(user, habit, "sleep"),
                _ => TestEvent.HabitCompleted(user, habit, "sleep"),
            };
            await factory.SendAsync(testEvent, occurredAt: step == "created" ? createdAt : null);
            await factory.WaitUntilDrainedAsync();
        }

        var item = await factory.GetItemAsync("HABITS", $"HABIT#{TestEvent.Id(user)}#{TestEvent.Id(habit)}");
        Assert.NotNull(item);
        var closed = steps.Any(s => s != "created");
        Assert.Equal(closed ? "inactive" : "active", item["status"].S);
        Assert.Equal(closed, item.ContainsKey("expiresAt"));
        Assert.Equal(TestEvent.Id(user), item["userId"].S);
        Assert.Equal(TestEvent.Id(habit), item["habitId"].S);
        Assert.Equal("sleep", item["activityType"].S);

        // createdOn is the UTC date of occurredAt: 23:30 at -03:00 is the next day in UTC.
        Assert.Equal("2026-11-21", item["createdOn"].S);
        if (closed)
        {
            var expires = DateTimeOffset.FromUnixTimeSeconds(long.Parse(item["expiresAt"].N, CultureInfo.InvariantCulture));
            Assert.InRange(expires - factory.Clock.GetUtcNow(), TimeSpan.FromDays(29), TimeSpan.FromDays(31));
        }

        Assert.Empty(factory.Sink.For("reminder", user));
    }

    /// <summary>Data-model.md section 2: a log before its habit exists is recorded, and expires 8 days after its day at midnight UTC.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_log_before_its_habit_is_recorded()
    {
        factory.Start();
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 2);

        await factory.SendAllAndDrainAsync(TestEvent.ActivityLogged(user, habit, day, "missed"));

        var item = await factory.GetItemAsync("LOGGED#2026-12-02", $"HABIT#{TestEvent.Id(habit)}");
        Assert.NotNull(item);
        Assert.Equal(TestEvent.Id(user), item["userId"].S);
        Assert.Equal(
            new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
            item["expiresAt"].N);
        Assert.Null(await factory.GetItemAsync("HABITS", $"HABIT#{TestEvent.Id(user)}#{TestEvent.Id(habit)}"));
        Assert.DoesNotContain(factory.Sink.Entries, e => e.Entry.UserId == user);
    }

    #endregion
}
