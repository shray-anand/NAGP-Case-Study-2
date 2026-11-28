using System.Net;
using Microsoft.EntityFrameworkCore;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>Every row of the Habit lookup outcome table (research R10, FR-017, FR-035, US2-5 to US2-7).</summary>
public sealed class HabitLookupTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>US2-6: a teammate's shared habit (<c>ownedByCaller: false</c>) is a 403.</summary>
    [Fact]
    public async Task A_habit_the_caller_does_not_own_is_forbidden()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member, ownedByCaller: false);

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done");

        await AssertRefusedAsync(response, HttpStatusCode.Forbidden, habitId);
    }

    /// <summary>US2-5, FR-006: a completed or archived habit is a 409, so its days can't be logged or changed.</summary>
    /// <param name="status">The habit's status.</param>
    [Theory]
    [InlineData("completed")]
    [InlineData("archived")]
    public async Task A_habit_that_is_no_longer_active_is_a_conflict(string status)
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member, status: status);

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done");

        var body = await AssertRefusedAsync(response, HttpStatusCode.Conflict, habitId);
        Assert.Equal("This habit is no longer active.", body.GetProperty("detail").GetString());
    }

    /// <summary>Habit's 404 and 401 pass through unchanged.</summary>
    /// <param name="habitAnswer">What Habit answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task Habit_404_and_401_pass_through(HttpStatusCode habitAnswer)
    {
        var member = TestMembers.Create(factory);
        var habitId = Guid.NewGuid();
        factory.HabitApi.Respond(habitId, habitAnswer);

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done");

        await AssertRefusedAsync(response, habitAnswer, habitId);
    }

    /// <summary>
    /// US2-7: a timeout, a refused connection and a 500 each give 503, store nothing and log one
    /// <c>habit_lookup_failed</c> with the matching kind.
    /// </summary>
    /// <param name="failure">How Habit fails.</param>
    /// <param name="kind">The logged kind.</param>
    [Theory]
    [InlineData("timeout", "timeout")]
    [InlineData("refused", "unreachable")]
    [InlineData("500", "status_5xx")]
    public async Task An_unreachable_Habit_gives_503_and_stores_nothing(string failure, string kind)
    {
        var member = TestMembers.Create(factory);
        var habitId = Guid.NewGuid();
        switch (failure)
        {
            case "timeout":
                factory.HabitApi.Delay(habitId, TimeSpan.FromMilliseconds(TrackingFactory.HabitTimeoutMs * 4));
                break;
            case "refused":
                factory.HabitApi.Refuse(habitId);
                break;
            default:
                factory.HabitApi.Respond(habitId, HttpStatusCode.InternalServerError);
                break;
        }

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done");

        var body = await AssertRefusedAsync(response, HttpStatusCode.ServiceUnavailable, habitId);
        Assert.Equal("Couldn't check the habit right now. Try again.", body.GetProperty("detail").GetString());
        var logged = Assert.Single(factory.Logs.WithEvent("habit_lookup_failed"), e => Equals(e["habitId"], habitId));
        Assert.Equal(kind, logged["kind"]);
    }

    /// <summary>FR-035: the request to Habit carries the caller's exact <c>Authorization</c> header and the request's correlation ID.</summary>
    [Fact]
    public async Task The_callers_own_token_and_correlation_id_are_forwarded()
    {
        var member = TestMembers.Create(factory);
        var habitId = factory.NewHabit(member);

        using var response = await factory.LogAsync(member, habitId, factory.Today, "done", correlationId: "lookup-corr-1");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var request = Assert.Single(factory.HabitApi.Requests, r => r.Path == $"/api/habits/{habitId}");
        Assert.Equal($"Bearer {member.Token}", request.Authorization);
        Assert.Equal("lookup-corr-1", request.CorrelationId);
    }

    #endregion

    #region Private methods

    /// <summary>Asserts the status and the contract shape, and that no entry was stored; returns the problem body.</summary>
    private async Task<System.Text.Json.JsonElement> AssertRefusedAsync(HttpResponseMessage response, HttpStatusCode status, Guid habitId)
    {
        Assert.Equal(status, response.StatusCode);
        var body = await TrackingFactory.AssertMatchesContract(response, "logActivity");
        Assert.False(await factory.WithDbAsync(db => db.ActivityEntries.AnyAsync(e => e.HabitId == habitId, TestContext.Current.CancellationToken)));
        return body;
    }

    #endregion
}
