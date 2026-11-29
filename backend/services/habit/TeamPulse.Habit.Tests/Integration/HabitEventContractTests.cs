using System.Text.Json;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>
/// Every published Habit event matches its contract, carries the request's correlation ID and trace,
/// and edits publish nothing (FR-021, FR-025 to FR-027, data-model.md section 5).
/// </summary>
public sealed class HabitEventContractTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Constants and fields

    /// <summary>A W3C trace ID the requests continue.</summary>
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";

    #endregion

    #region Tests

    /// <summary>
    /// <c>HabitCreated</c> and <c>HabitArchived</c> match their schemas, with the habit's IDs, type and
    /// visibility, the request's correlation ID and the request's trace ID.
    /// </summary>
    [Fact]
    public async Task Created_and_archived_events_match_their_contracts_and_the_request()
    {
        var owner = TestMembers.Create(factory);
        using var created = await SendTracedAsync(owner, HttpMethod.Post, HabitFactory.HabitsPath,
            new { name = factory.NewName(), activityType = "mindfulness", visibility = "team-shared" }, "evt-create-1");
        var habit = await HabitFactory.ReadAsync<HabitDto>(created);
        using var archived = await SendTracedAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "archived" }, "evt-archive-1");

        var entries = await factory.Bus.WaitForAsync(all => all.Count(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)) == 2, TimeSpan.FromSeconds(10));
        var mine = entries.Where(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)).ToList();

        foreach (var (detailType, correlationId) in new[] { ("HabitCreated", "evt-create-1"), ("HabitArchived", "evt-archive-1") })
        {
            var entry = Assert.Single(mine, e => e.DetailType == detailType);
            var envelope = HabitFactory.AssertEventMatchesContract(entry);
            Assert.Equal("teampulse.habit", entry.Source);
            Assert.Equal(correlationId, envelope.GetProperty("correlationId").GetString());
            Assert.Contains($"-{TraceId}-", envelope.GetProperty("traceparent").GetString(), StringComparison.Ordinal);
            var data = envelope.GetProperty("data");
            Assert.Equal(habit.Id, data.GetProperty("habitId").GetGuid());
            Assert.Equal(owner.UserId, data.GetProperty("userId").GetGuid());
            Assert.Equal(owner.TeamId, data.GetProperty("teamId").GetGuid());
            Assert.Equal("mindfulness", data.GetProperty("activityType").GetString());
            Assert.Equal("team-shared", data.GetProperty("visibility").GetString());
        }
    }

    /// <summary>FR-021: edits publish nothing.</summary>
    [Fact]
    public async Task Edits_publish_nothing()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner);
        await factory.Bus.WaitForAsync(all => all.Any(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));

        using var edit = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}",
            new { name = factory.NewName("Renamed"), visibility = "team-shared" });
        await Task.Delay(1000, TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.OK, edit.StatusCode);
        var mine = factory.Bus.Entries.Where(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)).ToList();
        Assert.Equal(["HabitCreated"], mine.Select(e => e.DetailType));
    }

    /// <summary>FR-025: no event carries a name or a description; the factory's scan also checks this on disposal.</summary>
    [Fact]
    public async Task Events_carry_no_text()
    {
        var owner = TestMembers.Create(factory);
        var name = factory.NewName();
        var description = factory.NewDescription();
        var habit = await factory.CreateHabitAsync(owner, name: name, description: description);

        var entries = await factory.Bus.WaitForAsync(all => all.Any(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));
        var detail = entries.Single(e => e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)).Detail;

        Assert.DoesNotContain(name, detail, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(description, detail, StringComparison.OrdinalIgnoreCase);
        using var envelope = JsonDocument.Parse(detail);
        Assert.False(envelope.RootElement.GetProperty("data").TryGetProperty("name", out _));
    }

    #endregion

    #region Private methods

    /// <summary>Sends a request that continues the <see cref="TraceId"/> trace, with a correlation ID.</summary>
    private async Task<HttpResponseMessage> SendTracedAsync(TestMember member, HttpMethod method, string path, object body, string correlationId)
    {
        using var client = factory.ClientFor(member);
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = System.Net.Http.Json.JsonContent.Create(body),
        };
        request.Headers.TryAddWithoutValidation("X-Correlation-ID", correlationId);
        request.Headers.TryAddWithoutValidation("traceparent", $"00-{TraceId}-00f067aa0ba902b7-01");
        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {path} answered {(int)response.StatusCode}");
        return response;
    }

    #endregion
}
