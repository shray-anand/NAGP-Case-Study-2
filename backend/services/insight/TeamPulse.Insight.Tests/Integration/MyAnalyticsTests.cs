using System.Net;
using System.Text.Json;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// <c>getMyAnalytics</c> over seeded items (task T016; data-model.md section 9 <c>MemberAnalytics</c>,
/// FR-001 to FR-007, FR-012). Every body is checked against insight.yaml.
/// </summary>
public sealed class MyAnalyticsTests(InsightFactory factory) : IClassFixture<InsightFactory>
{
    #region Tests

    /// <summary>Every field: totals, one day per date, five types in order, the streak trend, longest run and best streak.</summary>
    [Fact]
    public async Task Every_field_is_built_from_the_callers_items()
    {
        var member = TestMembers.Create(factory);
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(-2), "exercise", done: 1, missed: 0);
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(-1), "exercise", done: 1, missed: 1, completed: 1);
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(0), "sleep", done: 0, missed: 1);
        // Outside the range: never counted.
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(-3), "exercise", done: 1, missed: 0);
        await AnalyticsSeed.HabitRunsAsync(factory, member.UserId, "exercise", [$"{factory.DayText(-3)}/{factory.DayText(-1)}"], longestStreak: 5);

        var body = await GetMineAsync(member, factory.Range(-2));

        Assert.Equal(factory.DayText(-2), body.GetProperty("from").GetString());
        Assert.Equal(factory.DayText(0), body.GetProperty("to").GetString());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("activityType").ValueKind);
        AssertFigure(body.GetProperty("total"), 2, 2, 50, 1);
        var days = body.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal([factory.DayText(-2), factory.DayText(-1), factory.DayText(0)], days.Select(d => d.GetProperty("date").GetString()));
        AssertFigure(days[0], 1, 0, 100, 0);
        AssertFigure(days[1], 1, 1, 50, 1);
        AssertFigure(days[2], 0, 1, 0, 0);

        var types = body.GetProperty("activityTypes").EnumerateArray().ToList();
        Assert.Equal(ActivityTypes.All, types.Select(t => t.GetProperty("activityType").GetString()));
        var exercise = types[0];
        AssertFigure(exercise.GetProperty("total"), 2, 1, 67, 1);
        Assert.Equal([2, 3, 0], exercise.GetProperty("streakTrend").EnumerateArray().Select(p => p.GetProperty("streak").GetInt32()));
        Assert.Equal(3, exercise.GetProperty("longestRunInRange").GetInt32());
        Assert.Equal(5, exercise.GetProperty("bestStreak").GetInt32());
        var hydration = types[1];
        AssertFigure(hydration.GetProperty("total"), 0, 0, null, 0);
        Assert.All(hydration.GetProperty("days").EnumerateArray(), d => AssertFigure(d, 0, 0, null, 0));
        Assert.Equal(0, hydration.GetProperty("bestStreak").GetInt32());
    }

    /// <summary>A member with no entries sees every day, all zeros, with no completion rate.</summary>
    [Fact]
    public async Task An_empty_range_is_all_zeros()
    {
        var member = TestMembers.Create(factory);

        var body = await GetMineAsync(member, factory.Range(-6));

        AssertFigure(body.GetProperty("total"), 0, 0, null, 0);
        Assert.Equal(7, body.GetProperty("days").GetArrayLength());
        Assert.All(body.GetProperty("days").EnumerateArray(), d => AssertFigure(d, 0, 0, null, 0));
        Assert.All(
            body.GetProperty("activityTypes").EnumerateArray().SelectMany(t => t.GetProperty("streakTrend").EnumerateArray()),
            p => Assert.Equal(0, p.GetProperty("streak").GetInt32()));
    }

    /// <summary>With a filter, only that type is counted and listed.</summary>
    [Fact]
    public async Task A_filter_selects_one_type()
    {
        var member = TestMembers.Create(factory);
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(0), "exercise", done: 1, missed: 0);
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(0), "sleep", done: 0, missed: 1);

        var body = await GetMineAsync(member, factory.Range(-1, activityType: "sleep"));

        Assert.Equal("sleep", body.GetProperty("activityType").GetString());
        AssertFigure(body.GetProperty("total"), 0, 1, 0, 0);
        Assert.Equal(["sleep"], body.GetProperty("activityTypes").EnumerateArray().Select(t => t.GetProperty("activityType").GetString()));
    }

    /// <summary>FR-012: another member's seeded items never appear; only the caller's own partition is read.</summary>
    [Fact]
    public async Task Only_the_callers_own_items_are_read()
    {
        var member = TestMembers.Create(factory);
        var other = TestMembers.TeammateOf(factory, member);
        await AnalyticsSeed.MemberDayAsync(factory, other.UserId, factory.Day(0), "exercise", done: 4, missed: 0);
        await AnalyticsSeed.HabitRunsAsync(factory, other.UserId, "exercise", [$"{factory.DayText(-1)}/{factory.DayText(0)}"], longestStreak: 9);

        var body = await GetMineAsync(member, factory.Range(-1));

        AssertFigure(body.GetProperty("total"), 0, 0, null, 0);
        Assert.Equal(0, body.GetProperty("activityTypes")[0].GetProperty("bestStreak").GetInt32());
    }

    /// <summary>Invalid fields answer <c>400</c> with the messages of data-model.md section 10.</summary>
    [Fact]
    public async Task Invalid_fields_are_400()
    {
        var member = TestMembers.Create(factory);

        using var response = await factory.GetAsync(
            member, $"{InsightFactory.MinePath}?today={factory.DayText(0)}&from={factory.DayText(-100)}&to={factory.DayText(1)}&activityType=yoga");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await InsightFactory.AssertMatchesContract(response, "getMyAnalytics");
        var errors = problem.GetProperty("errors");
        Assert.Equal(AnalyticsRangeRules.FutureMessage, errors.GetProperty("to")[0].GetString());
        Assert.Equal(AnalyticsRangeRules.ActivityTypeMessage, errors.GetProperty("activityType")[0].GetString());

        using var missing = await factory.GetAsync(member, InsightFactory.MinePath);
        var missingProblem = await InsightFactory.AssertMatchesContract(missing, "getMyAnalytics");
        Assert.Equal(AnalyticsRangeRules.TodayMessage, missingProblem.GetProperty("errors").GetProperty("today")[0].GetString());
    }

    #endregion

    #region Private methods

    /// <summary>Reads the caller's analytics, expecting <c>200</c> and a body matching the contract.</summary>
    private async Task<JsonElement> GetMineAsync(TestMember member, string query)
    {
        using var response = await factory.GetAsync(member, InsightFactory.MinePath + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await InsightFactory.AssertMatchesContract(response, "getMyAnalytics");
    }

    /// <summary>Checks a member figure's counts and rate.</summary>
    private static void AssertFigure(JsonElement figure, int done, int missed, int? rate, int completed)
    {
        Assert.Equal(done, figure.GetProperty("done").GetInt32());
        Assert.Equal(missed, figure.GetProperty("missed").GetInt32());
        Assert.Equal(completed, figure.GetProperty("completed").GetInt32());
        var actual = figure.GetProperty("completionRate");
        Assert.Equal(rate, actual.ValueKind == JsonValueKind.Null ? null : actual.GetInt32());
    }

    #endregion
}
