using System.Net;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Habits.Application.Abstractions;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>
/// The transactional outbox against Postgres (FR-022, FR-023, SC-004, SC-005, research R4, R15): the
/// event commits with its change, a bus outage loses nothing, a restart resends with the same
/// <c>eventId</c>, two publishers send no row twice, and old published rows are removed.
/// </summary>
public sealed class OutboxTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Tests

    /// <summary>FR-022: creating a habit commits the habit and its outbox row together.</summary>
    [Fact]
    public async Task A_habit_and_its_event_are_stored_together()
    {
        var owner = TestMembers.Create(factory);

        var habit = await factory.CreateHabitAsync(owner);

        var rows = await RowsForAsync(factory, habit.Id);
        var row = Assert.Single(rows);
        Assert.Equal("HabitCreated", row.DetailType);
        Assert.True(await factory.WithDbAsync(db => db.Habits.AnyAsync(h => h.Id == habit.Id, TestContext.Current.CancellationToken)));
    }

    /// <summary>FR-022: a save that fails (a forced unique violation) stores neither the habit nor its event.</summary>
    [Fact]
    public async Task A_failed_save_stores_neither()
    {
        var owner = TestMembers.Create(factory);
        var existing = await factory.CreateHabitAsync(owner);
        var before = await factory.WithDbAsync(db => db.OutboxMessages.CountAsync(TestContext.Current.CancellationToken));

        await using var scope = factory.Services.CreateAsyncScope();
        var duplicate = Habit.Create(owner.UserId, owner.TeamId, HabitName.Create(factory.NewName()), null, ActivityType.Sleep, Visibility.Private, factory.Clock.GetUtcNow());
        var newId = duplicate.Id;
        typeof(Habit).GetProperty(nameof(Habit.Id))!.SetValue(duplicate, existing.Id, BindingFlags.NonPublic, null, null, null);
        scope.ServiceProvider.GetRequiredService<IHabitRepository>().Add(duplicate);

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            scope.ServiceProvider.GetRequiredService<IHabitUnitOfWork>().SaveAsync(TestContext.Current.CancellationToken));

        Assert.Equal(before, await factory.WithDbAsync(db => db.OutboxMessages.CountAsync(TestContext.Current.CancellationToken)));
        Assert.Empty(await RowsForAsync(factory, newId));
    }

    /// <summary>SC-004: with the bus healthy, the event reaches it within 10 seconds.</summary>
    [Fact]
    public async Task The_event_reaches_a_healthy_bus_within_10_seconds()
    {
        var owner = TestMembers.Create(factory);

        var habit = await factory.CreateHabitAsync(owner);

        await factory.Bus.WaitForAsync(entries => entries.Any(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));
    }

    /// <summary>
    /// FR-023, SC-005: while the bus fails every call, 20 creates are all accepted and every row counts
    /// its failed attempts; after recovery all 20 events arrive within the backoff cap plus a poll, once each.
    /// </summary>
    [Fact]
    public async Task A_bus_outage_loses_nothing()
    {
        var owner = TestMembers.Create(factory);
        factory.Bus.FailEveryCall();
        var ids = new List<Guid>();
        try
        {
            for (var i = 0; i < 20; i++)
            {
                ids.Add((await factory.CreateHabitAsync(owner)).Id);
            }

            await WaitUntilAsync(async () => (await RowsForAsync(factory, ids)).All(r => r.Attempts > 0 && r.PublishedAt is null && r.LastError == OutboxPublisher<Infrastructure.Persistence.HabitDbContext>.CallFailedCode));
        }
        finally
        {
            factory.Bus.Recover();
        }

        // The cap is 1 s and the poll 0.2 s in tests; 10 s leaves room for a slow machine.
        var entries = await factory.Bus.WaitForAsync(
            all => ids.All(id => all.Any(e => e.Detail.Contains(id.ToString(), StringComparison.Ordinal))), TimeSpan.FromSeconds(10));
        foreach (var id in ids)
        {
            Assert.Single(entries, e => e.Detail.Contains(id.ToString(), StringComparison.Ordinal));
        }
    }

    /// <summary>SC-005: rows left unpublished by a stopped service are sent by the next one, with their original <c>eventId</c>.</summary>
    [Fact]
    public async Task A_restart_publishes_the_waiting_rows_with_their_original_event_ids()
    {
        var database = await TestDatabase.CreateAsync(factory.Postgres, "habit");
        var ids = new List<Guid>();
        List<OutboxMessage> waiting;
        var first = HabitFactory.ForDatabase(factory.Postgres, database);
        try
        {
            first.Bus.FailEveryCall();
            var owner = TestMembers.Create(first);
            for (var i = 0; i < 3; i++)
            {
                ids.Add((await first.CreateHabitAsync(owner)).Id);
            }

            waiting = await RowsForAsync(first, ids);
            Assert.All(waiting, r => Assert.Null(r.PublishedAt));
        }
        finally
        {
            first.Dispose();
        }

        using var second = HabitFactory.ForDatabase(factory.Postgres, database);
        _ = second.Services;
        var entries = await second.Bus.WaitForAsync(all => ids.All(id => all.Any(e => e.Detail.Contains(id.ToString(), StringComparison.Ordinal))), TimeSpan.FromSeconds(10));

        var sentIds = entries.Select(e => JsonDocument.Parse(e.Detail).RootElement.GetProperty("eventId").GetGuid()).ToHashSet();
        Assert.All(waiting, row => Assert.Contains(row.Id, sentIds));
        Assert.All(waiting, row => Assert.Contains(entries, e => e.Detail == row.Detail));
    }

    /// <summary>Research R4: two publishers on one database never send the same row twice.</summary>
    [Fact]
    public async Task Two_publishers_send_no_row_twice()
    {
        var database = await TestDatabase.CreateAsync(factory.Postgres, "habit");
        using var first = HabitFactory.ForDatabase(factory.Postgres, database);
        using var second = HabitFactory.ForDatabase(factory.Postgres, database);
        _ = second.Services;
        var owner = TestMembers.Create(first);
        var ids = new List<Guid>();
        for (var i = 0; i < 30; i++)
        {
            ids.Add((await first.CreateHabitAsync(owner)).Id);
        }

        await WaitUntilAsync(() => Task.FromResult(ids.All(id =>
            first.Bus.Entries.Concat(second.Bus.Entries).Any(e => e.Detail.Contains(id.ToString(), StringComparison.Ordinal)))));

        var all = first.Bus.Entries.Concat(second.Bus.Entries).Select(e => JsonDocument.Parse(e.Detail).RootElement.GetProperty("eventId").GetGuid()).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
        Assert.Equal(30, all.Count);
    }

    /// <summary>Research R4: rows published more than 7 days ago are deleted; newer ones are kept.</summary>
    [Fact]
    public async Task Rows_published_more_than_7_days_ago_are_deleted()
    {
        var database = await TestDatabase.CreateAsync(factory.Postgres, "habit");
        var oldId = Guid.CreateVersion7();
        var recentId = Guid.CreateVersion7();
        using (var seeding = HabitFactory.ForDatabase(factory.Postgres, database))
        {
            var now = seeding.Clock.GetUtcNow();
            await seeding.WithDbAsync(async db =>
            {
                var old = OutboxMessage.Create(oldId, "HabitCreated", "{}", now.AddDays(-9));
                old.MarkPublished(now.AddDays(-8));
                var recent = OutboxMessage.Create(recentId, "HabitCreated", "{}", now.AddDays(-7));
                recent.MarkPublished(now.AddDays(-6));
                db.OutboxMessages.AddRange(old, recent);
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            });
        }

        // A starting publisher runs a retention pass first.
        using var restarted = HabitFactory.ForDatabase(factory.Postgres, database);
        _ = restarted.Services;
        await WaitUntilAsync(() => restarted.WithDbAsync(db => db.OutboxMessages.AllAsync(m => m.Id != oldId, TestContext.Current.CancellationToken)));

        Assert.True(await restarted.WithDbAsync(db => db.OutboxMessages.AnyAsync(m => m.Id == recentId, TestContext.Current.CancellationToken)));
    }

    #endregion

    #region Private methods

    /// <summary>The outbox rows whose envelope names <paramref name="habitId"/>.</summary>
    private static Task<List<OutboxMessage>> RowsForAsync(HabitFactory host, Guid habitId) => RowsForAsync(host, [habitId]);

    /// <summary>The outbox rows whose envelope names any of <paramref name="habitIds"/>.</summary>
    private static async Task<List<OutboxMessage>> RowsForAsync(HabitFactory host, IReadOnlyCollection<Guid> habitIds)
    {
        var rows = await host.WithDbAsync(db => db.OutboxMessages.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        return rows.Where(r => habitIds.Any(id => r.Detail.Contains(id.ToString(), StringComparison.Ordinal))).ToList();
    }

    /// <summary>Polls <paramref name="condition"/> every 100 ms for up to 15 seconds.</summary>
    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition didn't hold within 15 seconds.");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }
    }

    #endregion
}
