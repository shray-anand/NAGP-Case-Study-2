using System.Net;
using System.Text.Json;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// Streak reads (US1, FR-019 to FR-022, specs/004-event-pipeline-streaks research R8): one habit and the
/// list, the lapse rule for the member's day, <c>today</c> validation and paging. Every body is checked
/// against the contract (FR-027).
/// </summary>
public sealed class StreakReadTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>A stored streak whose latest done day is yesterday is still current.</summary>
    [Fact]
    public async Task A_stored_streak_is_returned()
    {
        var member = TestMembers.Create(factory);
        var habitId = Guid.NewGuid();
        await factory.SeedStreakAsync(member, habitId, 3, 5, factory.Today.AddDays(-1));

        using var response = await factory.SendAsync(member, HttpMethod.Get, TrackingFactory.StreakPath(habitId, factory.DayText(0)));
        var body = await TrackingFactory.AssertMatchesContract(response, "getStreak");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(habitId, body.GetProperty("habitId").GetGuid());
        Assert.Equal(3, body.GetProperty("currentStreak").GetInt32());
        Assert.Equal(5, body.GetProperty("longestStreak").GetInt32());
    }

    /// <summary>A run whose latest done day is two days before the member's day has lapsed: 0, longest kept.</summary>
    [Fact]
    public async Task A_lapsed_streak_reads_as_zero()
    {
        var member = TestMembers.Create(factory);
        var habitId = Guid.NewGuid();
        await factory.SeedStreakAsync(member, habitId, 4, 4, factory.Today.AddDays(-2));

        var today = await ReadAsync(member, habitId, factory.DayText(0));
        var yesterday = await ReadAsync(member, habitId, factory.DayText(-1));

        Assert.Equal((0, 4), today);
        Assert.Equal((4, 4), yesterday);
    }

    /// <summary>A habit with no streak data reads as zeros: "no streak yet".</summary>
    [Fact]
    public async Task No_data_reads_as_zeros()
    {
        var member = TestMembers.Create(factory);

        Assert.Equal((0, 0), await ReadAsync(member, Guid.NewGuid(), factory.DayText(0)));
    }

    /// <summary>The list holds only the caller's streaks, ordered by habit ID, with the lapse rule applied.</summary>
    [Fact]
    public async Task The_list_holds_only_the_callers_streaks_in_habit_order()
    {
        var member = TestMembers.Create(factory);
        var someoneElse = TestMembers.Create(factory);
        var habits = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).ToList();
        await factory.SeedStreakAsync(member, habits[0], 2, 2, factory.Today);
        await factory.SeedStreakAsync(member, habits[1], 1, 3, factory.Today.AddDays(-5));
        await factory.SeedStreakAsync(member, habits[2], 0, 0, null);
        await factory.SeedStreakAsync(someoneElse, Guid.NewGuid(), 9, 9, factory.Today);

        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.StreaksPath}?today={factory.DayText(0)}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TrackingFactory.AssertMatchesContract(response, "listStreaks");

        var items = body.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(3, body.GetProperty("total").GetInt32());
        Assert.Equal(habits.OrderBy(h => h.ToString("D"), StringComparer.Ordinal), items.Select(i => i.GetProperty("habitId").GetGuid()));
        var byHabit = items.ToDictionary(i => i.GetProperty("habitId").GetGuid());
        Assert.Equal(2, byHabit[habits[0]].GetProperty("currentStreak").GetInt32());
        Assert.Equal(0, byHabit[habits[1]].GetProperty("currentStreak").GetInt32());
        Assert.Equal(3, byHabit[habits[1]].GetProperty("longestStreak").GetInt32());
    }

    /// <summary>Paging picks the slice; <c>total</c> counts every streak.</summary>
    [Fact]
    public async Task Pages()
    {
        var member = TestMembers.Create(factory);
        for (var i = 0; i < 5; i++)
        {
            await factory.SeedStreakAsync(member, Guid.NewGuid(), 1, 1, factory.Today);
        }

        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.StreaksPath}?today={factory.DayText(0)}&page=2&pageSize=2");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await TrackingFactory.AssertMatchesContract(response, "listStreaks");

        Assert.Equal(2, body.GetProperty("items").GetArrayLength());
        Assert.Equal(2, body.GetProperty("page").GetInt32());
        Assert.Equal(2, body.GetProperty("pageSize").GetInt32());
        Assert.Equal(5, body.GetProperty("total").GetInt32());
    }

    /// <summary>A missing, malformed or out-of-range <c>today</c> is a <c>400</c> keyed by <c>today</c>, on both operations.</summary>
    /// <param name="query">The query string, without <c>?</c>.</param>
    [Theory]
    [InlineData("")]
    [InlineData("today=2026-1-5")]
    [InlineData("today=yesterday")]
    [InlineData("today=OFFSET-2")]
    [InlineData("today=OFFSET+2")]
    public async Task An_invalid_today_is_a_field_error(string query)
    {
        var member = TestMembers.Create(factory);
        var resolved = query.Replace("OFFSET-2", factory.DayText(-2), StringComparison.Ordinal)
            .Replace("OFFSET+2", factory.DayText(2), StringComparison.Ordinal);

        using var one = await factory.SendAsync(member, HttpMethod.Get, $"/api/tracking/habits/{Guid.NewGuid()}/streak?{resolved}");
        using var list = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.StreaksPath}?{resolved}");

        foreach (var (response, operation) in new[] { (one, "getStreak"), (list, "listStreaks") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await TrackingFactory.AssertMatchesContract(response, operation);
            Assert.Equal(StreakDay.Message, problem.GetProperty("errors").GetProperty("today")[0].GetString());
        }
    }

    /// <summary>An out-of-range <c>pageSize</c> is a field error, as on every list.</summary>
    [Fact]
    public async Task An_invalid_page_size_is_a_field_error()
    {
        var member = TestMembers.Create(factory);

        using var response = await factory.SendAsync(member, HttpMethod.Get, $"{TrackingFactory.StreaksPath}?today={factory.DayText(0)}&pageSize=101");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await TrackingFactory.AssertMatchesContract(response, "listStreaks");
        Assert.True(problem.GetProperty("errors").TryGetProperty("pageSize", out _));
    }

    #endregion

    #region Private methods

    /// <summary>Reads one streak and returns (current, longest), checking the contract.</summary>
    private async Task<(int Current, int Longest)> ReadAsync(TestMember member, Guid habitId, string today)
    {
        using var response = await factory.SendAsync(member, HttpMethod.Get, TrackingFactory.StreakPath(habitId, today));
        JsonElement body = await TrackingFactory.AssertMatchesContract(response, "getStreak");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (body.GetProperty("currentStreak").GetInt32(), body.GetProperty("longestStreak").GetInt32());
    }

    #endregion
}
