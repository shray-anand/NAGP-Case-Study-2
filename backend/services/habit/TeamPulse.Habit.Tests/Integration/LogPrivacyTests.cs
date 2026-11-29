using System.Net;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>
/// SC-007 and constitution Principle I: one full flow, then explicit checks that no log entry and no
/// event holds a habit name, a description or a token, and that each catalog log event carries exactly
/// its listed fields (data-model.md section 6), so no activity type, visibility or status is logged.
/// </summary>
public sealed class LogPrivacyTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Constants and fields

    /// <summary>The structured fields each catalog event may carry, from data-model.md section 6.</summary>
    private static readonly Dictionary<string, string[][]> AllowedFields = new(StringComparer.Ordinal)
    {
        ["habit_created"] = [["habitId"]],
        ["habit_updated"] = [["habitId"]],
        ["habit_status_changed"] = [["habitId"]],
        ["event_published"] = [["correlationId", "detailType", "eventId"]],
        ["event_publish_failed"] = [["attempts", "detailType", "errorCode", "eventId"], ["attempts", "batchSize", "detailType", "errorCode"]],
    };

    #endregion

    #region Tests

    /// <summary>Create, edit, complete and archive leave no name, description or token in any log entry or event.</summary>
    [Fact]
    public async Task A_full_flow_leaks_no_text_or_token()
    {
        var owner = TestMembers.Create(factory);
        var teammate = TestMembers.TeammateOf(factory, owner);
        var habit = await factory.CreateHabitAsync(owner, "sleep", "team-shared", description: factory.NewDescription());
        using var edit = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}",
            new { name = factory.NewName("Renamed"), description = factory.NewDescription(), visibility = "team-shared" });
        using var read = await factory.SendAsync(teammate, HttpMethod.Get, $"{HabitFactory.HabitsPath}/{habit.Id}");
        await factory.SetStatusAsync(owner, habit.Id, "completed");
        await factory.SetStatusAsync(owner, habit.Id, "archived");
        await factory.Bus.WaitForAsync(all => all.Count(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)) == 3, TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Empty(factory.Scan.FindLeaks(factory.Logs.Entries, factory.Bus.Entries));
    }

    /// <summary>Each catalog event logged so far carries exactly its listed fields: never a category, a status or text.</summary>
    [Fact]
    public async Task Catalog_events_carry_exactly_their_fields()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner);
        using var edit = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}",
            new { name = factory.NewName(), visibility = "private" });
        await factory.SetStatusAsync(owner, habit.Id, "archived");
        await factory.Bus.WaitForAsync(all => all.Count(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)) == 2, TimeSpan.FromSeconds(10));

        var catalog = factory.Logs.Entries.Where(e => e.EventId.Name is { } name && AllowedFields.ContainsKey(name)).ToList();
        Assert.Contains(catalog, e => e.EventId.Name == "habit_created");
        Assert.Contains(catalog, e => e.EventId.Name == "habit_updated");
        Assert.Contains(catalog, e => e.EventId.Name == "habit_status_changed");
        foreach (var entry in catalog)
        {
            var fields = entry.State.Select(p => p.Key).Where(k => k != "{OriginalFormat}").Order(StringComparer.Ordinal).ToArray();
            Assert.Contains(AllowedFields[entry.EventId.Name!], allowed => allowed.SequenceEqual(fields));
        }
    }

    #endregion
}
