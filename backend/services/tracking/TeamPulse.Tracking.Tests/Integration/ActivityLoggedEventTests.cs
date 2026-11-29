using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// <c>ActivityLogged</c> matches its contract and the stored entry, carries the request's correlation
/// and trace, commits with the entry, and survives a bus outage (FR-022 to FR-027, SC-004, SC-005).
/// </summary>
public sealed class ActivityLoggedEventTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Constants and fields

    /// <summary>A W3C trace ID the request continues.</summary>
    private const string TraceId = "0af7651916cd43dd8448eb211c80319c";

    #endregion

    #region Tests

    /// <summary>
    /// Creating and changing a day publish events that match the contract and the stored entry:
    /// <c>previousStatus</c> null on creation, the old status after the change; with the request's
    /// correlation ID and trace.
    /// </summary>
    [Fact]
    public async Task Events_match_the_contract_the_entry_and_the_request()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member, activityType: "exercise");
        var day = factory.Today.AddDays(-2);

        using var created = await factory.SendAsync(member, HttpMethod.Put, TrackingFactory.EntryPath(habitId, day), new { status = "done" },
            "act-create-1", $"00-{TraceId}-b7ad6b7169203331-01");
        using var changed = await factory.SendAsync(member, HttpMethod.Put, TrackingFactory.EntryPath(habitId, day), new { status = "missed" }, "act-change-1");
        var entry = await TrackingFactory.ReadAsync<EntryDto>(changed);

        var events = (await factory.Bus.WaitForAsync(all => all.Count(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal)) == 2, TimeSpan.FromSeconds(10)))
            .Where(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal))
            .Select(e => (Entry: e, Envelope: TrackingFactory.AssertEventMatchesContract(e)))
            .ToList();

        var first = events.Single(e => e.Envelope.GetProperty("correlationId").GetString() == "act-create-1");
        var second = events.Single(e => e.Envelope.GetProperty("correlationId").GetString() == "act-change-1");
        Assert.Equal("teampulse.tracking", first.Entry.Source);
        Assert.Contains($"-{TraceId}-", first.Envelope.GetProperty("traceparent").GetString(), StringComparison.Ordinal);
        foreach (var (_, envelope) in events)
        {
            var data = envelope.GetProperty("data");
            Assert.Equal(entry.Id, data.GetProperty("activityId").GetGuid());
            Assert.Equal(habitId, data.GetProperty("habitId").GetGuid());
            Assert.Equal(member.UserId, data.GetProperty("userId").GetGuid());
            Assert.Equal(member.TeamId, data.GetProperty("teamId").GetGuid());
            Assert.Equal("exercise", data.GetProperty("activityType").GetString());
            Assert.Equal(day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), data.GetProperty("activityDate").GetString());
        }

        Assert.Equal(JsonValueKind.Null, first.Envelope.GetProperty("data").GetProperty("previousStatus").ValueKind);
        Assert.Equal("done", first.Envelope.GetProperty("data").GetProperty("status").GetString());
        Assert.Equal("done", second.Envelope.GetProperty("data").GetProperty("previousStatus").GetString());
        Assert.Equal("missed", second.Envelope.GetProperty("data").GetProperty("status").GetString());
    }

    /// <summary>FR-022: an entry and its outbox row commit together.</summary>
    [Fact]
    public async Task The_entry_and_its_event_commit_together()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done");
        var entry = await TrackingFactory.ReadAsync<EntryDto>(response);

        var rows = await factory.WithDbAsync(db => db.OutboxMessages.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        var row = Assert.Single(rows, r => r.Detail.Contains(entry.Id.ToString(), StringComparison.Ordinal));
        Assert.Equal("ActivityLogged", row.DetailType);
    }

    /// <summary>
    /// SC-005: while the bus fails every call, 10 days across two habits are all accepted; after
    /// recovery all 10 events arrive within the backoff cap plus a poll, each once.
    /// </summary>
    [Fact]
    public async Task A_bus_outage_loses_no_entry_event()
    {
        var member = TestMembers.Create(factory);
        var habits = new[] { factory.NewHabit(member), factory.NewHabit(member, activityType: "sleep") };
        var ids = new List<Guid>();
        factory.Bus.FailEveryCall();
        try
        {
            foreach (var habitId in habits)
            {
                for (var offset = 0; offset > -5; offset--)
                {
                    using var response = await factory.LogAsync(member, habitId, factory.Today.AddDays(offset), "done");
                    Assert.True(response.IsSuccessStatusCode);
                    ids.Add((await TrackingFactory.ReadAsync<EntryDto>(response)).Id);
                }
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
        finally
        {
            factory.Bus.Recover();
        }

        var entries = await factory.Bus.WaitForAsync(all => ids.All(id => all.Any(e => e.Detail.Contains(id.ToString(), StringComparison.Ordinal))), TimeSpan.FromSeconds(10));
        foreach (var id in ids)
        {
            Assert.Single(entries, e => e.Detail.Contains(id.ToString(), StringComparison.Ordinal));
        }
    }

    #endregion
}
