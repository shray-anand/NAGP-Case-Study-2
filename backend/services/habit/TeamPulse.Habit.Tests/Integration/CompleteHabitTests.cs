using System.Net;
using System.Text.Json;

namespace TeamPulse.Habits.Tests.Integration;

/// <summary>Completing a habit for good (US3, FR-005, data-model.md section 1 state transitions).</summary>
public sealed class CompleteHabitTests(HabitFactory factory) : IClassFixture<HabitFactory>
{
    #region Tests

    /// <summary>US3-1: completing answers 200 with <c>completedOn</c> set to the UTC date; repeating it publishes nothing new.</summary>
    [Fact]
    public async Task Completing_sets_the_date_and_repeating_is_a_no_op()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner);

        using var response = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "completed" });
        var body = await HabitFactory.AssertMatchesContract(response, "setHabitStatus");
        await factory.Bus.WaitForAsync(all => all.Any(e => e.DetailType == "HabitCompleted" && e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));
        using var repeat = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "completed" });
        await Task.Delay(500, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("completed", body.GetProperty("status").GetString());
        Assert.Equal(DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), body.GetProperty("completedOn").GetString());
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.Single(factory.Bus.Entries, e => e.DetailType == "HabitCompleted" && e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal));
    }

    /// <summary><c>{"status":"active"}</c> is a field error, and completing an archived habit is a conflict.</summary>
    [Fact]
    public async Task Active_is_refused_and_archived_cannot_be_completed()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner);

        using var active = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "active" });
        await factory.SetStatusAsync(owner, habit.Id, "archived");
        using var complete = await factory.SendAsync(owner, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "completed" });

        var problem = await HabitFactory.AssertMatchesContract(active, "setHabitStatus");
        Assert.Equal(HttpStatusCode.BadRequest, active.StatusCode);
        Assert.Equal("Choose completed or archived.", problem.GetProperty("errors").GetProperty("status")[0].GetString());
        await HabitFactory.AssertMatchesContract(complete, "setHabitStatus");
        Assert.Equal(HttpStatusCode.Conflict, complete.StatusCode);
    }

    /// <summary>A teammate gets 403 and anyone else 404.</summary>
    [Fact]
    public async Task Only_the_owner_completes()
    {
        var owner = TestMembers.Create(factory);
        var teammate = TestMembers.TeammateOf(factory, owner);
        var stranger = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner, visibility: "team-shared");

        using var byTeammate = await factory.SendAsync(teammate, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "completed" });
        using var byStranger = await factory.SendAsync(stranger, HttpMethod.Put, $"{HabitFactory.HabitsPath}/{habit.Id}/status", new { status = "completed" });

        Assert.Equal(HttpStatusCode.Forbidden, byTeammate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);
    }

    /// <summary><c>HabitCompleted</c> matches its contract, with the habit's IDs and activity type and no date.</summary>
    [Fact]
    public async Task HabitCompleted_matches_its_contract()
    {
        var owner = TestMembers.Create(factory);
        var habit = await factory.CreateHabitAsync(owner, "nutrition");

        await factory.SetStatusAsync(owner, habit.Id, "completed");
        var entries = await factory.Bus.WaitForAsync(all => all.Any(e => e.DetailType == "HabitCompleted" && e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));

        var envelope = HabitFactory.AssertEventMatchesContract(entries.Single(e => e.DetailType == "HabitCompleted" && e.Detail.Contains(habit.Id.ToString(), StringComparison.Ordinal)));
        var data = envelope.GetProperty("data");
        Assert.Equal(habit.Id, data.GetProperty("habitId").GetGuid());
        Assert.Equal(owner.UserId, data.GetProperty("userId").GetGuid());
        Assert.Equal(owner.TeamId, data.GetProperty("teamId").GetGuid());
        Assert.Equal("nutrition", data.GetProperty("activityType").GetString());
        Assert.Equal(["activityType", "habitId", "teamId", "userId"], data.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(JsonValueKind.String, envelope.GetProperty("occurredAt").ValueKind);
    }

    #endregion
}
