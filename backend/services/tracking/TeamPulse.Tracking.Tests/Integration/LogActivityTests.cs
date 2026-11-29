using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>Logging a day as done or missed (US2-1 to US2-4, FR-014 to FR-018, SC-004).</summary>
public sealed class LogActivityTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>US2-1: the first log of a day answers 201 with <c>previousStatus: null</c>.</summary>
    [Fact]
    public async Task The_first_log_creates_the_entry()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done");
        var body = await TrackingFactory.AssertMatchesContract(response, "logActivity");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(habitId, body.GetProperty("habitId").GetGuid());
        Assert.Equal("done", body.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("previousStatus").ValueKind);
        Assert.Equal(factory.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), body.GetProperty("activityDate").GetString());
    }

    /// <summary>US2-2: changing the day answers 200 with the previous status set.</summary>
    [Fact]
    public async Task Changing_a_day_records_the_previous_status()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);
        using var first = await factory.LogAsync(member, habitId, factory.Today.AddDays(-1), "done");

        using var response = await factory.LogAsync(member, habitId, factory.Today.AddDays(-1), "missed");
        var body = await TrackingFactory.AssertMatchesContract(response, "logActivity");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("missed", body.GetProperty("status").GetString());
        Assert.Equal("done", body.GetProperty("previousStatus").GetString());
    }

    /// <summary>US2-3: the same status again answers 200, changes nothing and publishes nothing.</summary>
    [Fact]
    public async Task The_same_status_is_a_no_op()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);
        using var first = await factory.LogAsync(member, habitId, factory.Today, "missed");
        var created = await TrackingFactory.ReadAsync<EntryDto>(first);
        await factory.Bus.WaitForAsync(all => all.Any(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));

        using var again = await factory.LogAsync(member, habitId, factory.Today, "missed");
        var body = await TrackingFactory.ReadAsync<EntryDto>(again);
        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(created.UpdatedAt, body.UpdatedAt);
        Assert.Null(body.PreviousStatus);
        Assert.Single(factory.Bus.Entries, e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal));
    }

    /// <summary>Research R12: a day outside the window, or before the habit could exist, is a 400 on <c>activityDate</c>.</summary>
    /// <param name="offset">Days from the service's UTC date.</param>
    /// <param name="habitDaysAgo">How long ago the habit was created.</param>
    [Theory]
    [InlineData(2, 30)]
    [InlineData(-9, 30)]
    [InlineData(-4, 2)]
    public async Task A_day_outside_the_window_is_refused(int offset, int habitDaysAgo)
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member, daysAgo: habitDaysAgo);

        using var response = await factory.LogAsync(member, habitId, factory.Today.AddDays(offset), "done");
        var body = await TrackingFactory.AssertMatchesContract(response, "logActivity");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(
            "You can log today and the previous 7 days, from the day the habit was created.",
            body.GetProperty("errors").GetProperty("activityDate")[0].GetString());
    }

    /// <summary>A malformed date or status is a field error, never a binding error.</summary>
    [Fact]
    public async Task Malformed_input_gives_field_errors()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);

        using var response = await factory.SendAsync(member, HttpMethod.Put, $"/api/tracking/habits/{habitId}/entries/2026-02-30", new { status = "skipped" });
        var body = await TrackingFactory.AssertMatchesContract(response, "logActivity");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["activityDate", "status"], body.GetProperty("errors").EnumerateObject().Select(p => p.Name).Order());
        Assert.DoesNotContain(factory.HabitApi.Requests, r => r.Path.EndsWith(habitId.ToString(), StringComparison.Ordinal));
    }

    /// <summary>FR-017: the stored activity type is Habit's answer, whatever the body says.</summary>
    [Fact]
    public async Task The_activity_type_comes_from_Habit()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member, activityType: "mindfulness");

        using var response = await factory.SendAsync(member, HttpMethod.Put, TrackingFactory.EntryPath(habitId, factory.Today), new { status = "done", activityType = "sleep" });

        Assert.Equal("mindfulness", (await TrackingFactory.ReadAsync<EntryDto>(response)).ActivityType);
    }

    /// <summary>
    /// Research R9, SC-004: two simultaneous first logs of one day with the same status leave exactly
    /// one entry and one event, and neither request fails.
    /// </summary>
    [Fact]
    public async Task Simultaneous_first_logs_with_the_same_status_store_one_entry_and_one_event()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);

        var responses = await Task.WhenAll(
            factory.LogAsync(member, habitId, factory.Today, "done"),
            factory.LogAsync(member, habitId, factory.Today, "done"));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], responses.Select(r => r.StatusCode).Order());
        Assert.Equal(1, await CountEntriesAsync(habitId));
        await factory.Bus.WaitForAsync(all => all.Any(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Single(factory.Bus.Entries, e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal));
    }

    /// <summary>
    /// Research R9, SC-004: with different statuses, exactly two events; the later one's
    /// <c>previousStatus</c> is the earlier one's status, and the entry holds the later status.
    /// </summary>
    [Fact]
    public async Task Simultaneous_first_logs_with_different_statuses_publish_two_events()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);

        var responses = await Task.WhenAll(
            factory.LogAsync(member, habitId, factory.Today, "done"),
            factory.LogAsync(member, habitId, factory.Today, "missed"));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.All(responses, r => Assert.True(r.IsSuccessStatusCode));
        var events = (await factory.Bus.WaitForAsync(all => all.Count(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal)) == 2, TimeSpan.FromSeconds(10)))
            .Where(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal))
            .Select(e => JsonDocument.Parse(e.Detail).RootElement.GetProperty("data"))
            .ToList();
        var first = Assert.Single(events, d => d.GetProperty("previousStatus").ValueKind == JsonValueKind.Null);
        var second = Assert.Single(events, d => d.GetProperty("previousStatus").ValueKind == JsonValueKind.String);
        Assert.Equal(first.GetProperty("status").GetString(), second.GetProperty("previousStatus").GetString());
        var stored = await factory.WithDbAsync(db => db.ActivityEntries.AsNoTracking().SingleAsync(e => e.HabitId == habitId, TestContext.Current.CancellationToken));
        Assert.Equal(second.GetProperty("status").GetString(), stored.Status.Value);
    }

    #endregion

    #region Private methods

    /// <summary>How many entries the habit has.</summary>
    private Task<int> CountEntriesAsync(Guid habitId) =>
        factory.WithDbAsync(db => db.ActivityEntries.CountAsync(e => e.HabitId == habitId, TestContext.Current.CancellationToken));

    #endregion
}
