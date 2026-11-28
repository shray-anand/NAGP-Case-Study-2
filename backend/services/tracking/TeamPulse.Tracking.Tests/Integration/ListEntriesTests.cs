using System.Globalization;
using System.Net;
using System.Text.Json;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>The caller's activity history (FR-019, US4): ordering, the default range, filters, ranges and paging.</summary>
public sealed class ListEntriesTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>Newest day first, then by habit, over the default range of the last 30 days.</summary>
    [Fact]
    public async Task Newest_day_first_over_the_last_30_days()
    {
        var member = TestMembers.Create(factory);
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var (low, high) = a.CompareTo(b) < 0 ? (a, b) : (b, a);
        await SeedAsync(member, (high, 0, "done"), (low, 0, "missed"), (low, -1, "done"), (low, -29, "done"), (low, -30, "done"));

        using var response = await factory.SendAsync(member, HttpMethod.Get, TrackingFactory.EntriesPath);
        var body = await TrackingFactory.AssertMatchesContract(response, "listEntries");

        Assert.Equal(
            [(low, 0), (high, 0), (low, -1), (low, -29)],
            Items(body).Select(i => (i.HabitId, i.ActivityDate.DayNumber - factory.Today.DayNumber)));
        Assert.Equal(4, body.GetProperty("total").GetInt32());
    }

    /// <summary>Each filter alone and combined: habit, activity type, status, from and to.</summary>
    [Fact]
    public async Task Filters_alone_and_combined()
    {
        var member = TestMembers.Create(factory);
        var water = Guid.NewGuid();
        var sleep = Guid.NewGuid();
        await SeedAsync(member, (water, 0, "done"), (water, -1, "missed"), (water, -5, "done"));
        await SeedAsync(member, "sleep", (sleep, 0, "missed"), (sleep, -2, "done"));

        Assert.Equal(3, (await ListAsync(member, $"habitId={water}")).Count);
        Assert.Equal(2, (await ListAsync(member, "activityType=sleep")).Count);
        Assert.Equal(2, (await ListAsync(member, "status=missed")).Count);
        Assert.Equal(2, (await ListAsync(member, $"from={Day(-2)}&to={Day(-1)}")).Count);
        var combined = await ListAsync(member, $"habitId={water}&status=done&from={Day(-3)}");
        Assert.Equal([(water, 0)], combined.Select(i => (i.HabitId, i.ActivityDate.DayNumber - factory.Today.DayNumber)));
    }

    /// <summary>Paging picks the slice; <c>total</c> counts every match.</summary>
    [Fact]
    public async Task Pages()
    {
        var member = TestMembers.Create(factory);
        var habit = Guid.NewGuid();
        await SeedAsync(member, (habit, 0, "done"), (habit, -1, "done"), (habit, -2, "done"), (habit, -3, "done"), (habit, -4, "done"));

        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.EntriesPath}?page=2&pageSize=2");
        var body = await TrackingFactory.AssertMatchesContract(response, "listEntries");

        Assert.Equal([-2, -3], Items(body).Select(i => i.ActivityDate.DayNumber - factory.Today.DayNumber));
        Assert.Equal(5, body.GetProperty("total").GetInt32());
    }

    /// <summary>An inverted range, and a range of 366 days after <c>from</c>, are field errors; 365 is accepted.</summary>
    [Fact]
    public async Task Invalid_ranges_are_field_errors()
    {
        var member = TestMembers.Create(factory);

        using var inverted = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.EntriesPath}?from={Day(0)}&to={Day(-1)}");
        using var tooLong = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.EntriesPath}?from={Day(-366)}&to={Day(0)}");
        using var longest = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.EntriesPath}?from={Day(-365)}&to={Day(0)}");

        Assert.Equal(HttpStatusCode.BadRequest, inverted.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, longest.StatusCode);
        var problem = await TrackingFactory.AssertMatchesContract(inverted, "listEntries");
        Assert.Equal("Choose a date range of up to one year.", problem.GetProperty("errors").GetProperty("to")[0].GetString());
    }

    #endregion

    #region Private methods

    /// <summary>A day relative to the service's UTC date, as <c>YYYY-MM-DD</c>.</summary>
    private string Day(int offset) => factory.Today.AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The member's entries for <paramref name="query"/>.</summary>
    private async Task<List<EntryDto>> ListAsync(TestMember member, string query)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.EntriesPath}?{query}");
        return Items(await TrackingFactory.AssertMatchesContract(response, "listEntries"));
    }

    /// <summary>The page's items.</summary>
    private static List<EntryDto> Items(JsonElement page) =>
        page.GetProperty("items").Deserialize<List<EntryDto>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    /// <summary>Inserts hydration entries directly, at any day.</summary>
    private Task SeedAsync(TestMember member, params (Guid Habit, int Offset, string Status)[] entries) => SeedAsync(member, "hydration", entries);

    /// <summary>Inserts entries of <paramref name="activityType"/> directly, at any day, each logged on its own day.</summary>
    private Task SeedAsync(TestMember member, string activityType, params (Guid Habit, int Offset, string Status)[] entries) =>
        factory.WithDbAsync(async db =>
        {
            foreach (var (habit, offset, status) in entries)
            {
                // Logged on the day itself, so even old days satisfy the window the aggregate enforces.
                var loggedAt = factory.Clock.Start.AddDays(offset);
                var tracked = new TrackedHabit(habit, ActivityType.Parse(activityType), IsActive: true, OwnedByCaller: true, loggedAt.AddDays(-30));
                var entry = ActivityEntry.Log(member.UserId, member.TeamId, tracked, factory.Today.AddDays(offset), EntryStatus.Parse(status), loggedAt);
                entry.ClearDomainEvents();
                db.ActivityEntries.Add(entry);
            }

            return await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        });

    #endregion
}
