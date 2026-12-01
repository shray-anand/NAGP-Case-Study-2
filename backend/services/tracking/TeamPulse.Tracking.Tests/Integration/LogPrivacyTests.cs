using System.Net;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// SC-007 and constitution Principle I: one full flow, then explicit checks that no log entry and no
/// event holds a token or the habit name Habit returned, and that each catalog log event carries
/// exactly its listed fields (data-model.md section 6): never an entry status or an activity type.
/// </summary>
public sealed class LogPrivacyTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Constants and fields

    /// <summary>The structured fields each catalog event may carry, from data-model.md section 6.</summary>
    private static readonly Dictionary<string, string[][]> AllowedFields = new(StringComparer.Ordinal)
    {
        ["activity_logged"] = [["activityId", "changed", "habitId"]],
        ["habit_lookup_failed"] = [["habitId", "kind"]],
        ["streak_read_failed"] = [["kind"]],
        ["event_published"] = [["correlationId", "detailType", "eventId"]],
        ["event_publish_failed"] = [["attempts", "detailType", "errorCode", "eventId"], ["attempts", "batchSize", "detailType", "errorCode"]],
    };

    #endregion

    #region Tests

    /// <summary>Log, change, repeat and a failed lookup leave no token or habit name in any log entry or event.</summary>
    [Fact]
    public async Task A_full_flow_leaks_no_token_or_name()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);
        var unreachable = Guid.NewGuid();
        factory.HabitApi.Refuse(unreachable);

        using var created = await factory.LogAsync(member, habitId, factory.Today, "done");
        using var changed = await factory.LogAsync(member, habitId, factory.Today, "missed");
        using var repeated = await factory.LogAsync(member, habitId, factory.Today, "missed");
        using var failed = await factory.LogAsync(member, unreachable, factory.Today, "done");
        await factory.Bus.WaitForAsync(all => all.Count(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal)) == 2, TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        Assert.Empty(factory.Scan.FindLeaks(factory.Logs.Entries, factory.Bus.Entries));
    }

    /// <summary>Each catalog event carries exactly its listed fields.</summary>
    [Fact]
    public async Task Catalog_events_carry_exactly_their_fields()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);
        var unreachable = Guid.NewGuid();
        factory.HabitApi.Respond(unreachable, HttpStatusCode.BadGateway);
        using var created = await factory.LogAsync(member, habitId, factory.Today.AddDays(-1), "done");
        using var failed = await factory.LogAsync(member, unreachable, factory.Today, "done");
        await factory.Bus.WaitForAsync(all => all.Any(e => e.Detail.Contains(habitId.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));

        var catalog = factory.Logs.Entries.Where(e => e.EventId.Name is { } name && AllowedFields.ContainsKey(name)).ToList();
        Assert.Contains(catalog, e => e.EventId.Name == "activity_logged");
        Assert.Contains(catalog, e => e.EventId.Name == "habit_lookup_failed");
        foreach (var entry in catalog)
        {
            var fields = entry.State.Select(p => p.Key).Where(k => k != "{OriginalFormat}").Order(StringComparer.Ordinal).ToArray();
            Assert.Contains(AllowedFields[entry.EventId.Name!], allowed => allowed.SequenceEqual(fields));
        }
    }

    #endregion
}
