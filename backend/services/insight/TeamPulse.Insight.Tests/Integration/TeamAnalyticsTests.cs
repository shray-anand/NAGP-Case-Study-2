using System.Net;
using System.Text.Json;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// <c>getTeamAnalytics</c> over seeded <c>TeamBucket</c> items (task T032; data-model.md section 9
/// <c>TeamAggregatePolicy</c>, FR-008 to FR-014): every rule, withheld buckets, quickstart section 3's
/// exercise and sleep example, validation and route errors. Every body is checked against insight.yaml.
/// </summary>
public sealed class TeamAnalyticsTests(InsightFactory factory) : IClassFixture<InsightFactory>
{
    #region Tests

    /// <summary>
    /// Every rule: a shown bucket, a bucket of 2 withheld, a missing bucket withheld, each day combined over
    /// its shown buckets, each type's total, and the range total with the union's size.
    /// </summary>
    [Fact]
    public async Task Every_figure_follows_the_policy()
    {
        var member = TestMembers.Create(factory);
        var (a, b, c, d, e, f) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "exercise", [a, b, c], done: 2, missed: 1);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "sleep", [a], done: 1, missed: 0);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(-1), "exercise", [a, b], done: 2, missed: 0);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(-1), "hydration", [a, d, e, f], done: 3, missed: 1);
        // Outside the range: never counted.
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(-2), "exercise", [a, b, c, d], done: 9, missed: 9);

        var body = await GetTeamAsync(member, member.TeamId, factory.Range(-1));

        Assert.Equal(member.TeamId, body.GetProperty("teamId").GetGuid());
        Assert.Equal(3, body.GetProperty("minimumGroupSize").GetInt32());
        AssertShown(body.GetProperty("total"), 6, 5, 2, 71);
        var days = body.GetProperty("days");
        AssertShown(days[0], 4, 3, 1, 75);
        AssertShown(days[1], 3, 2, 1, 67);

        var types = body.GetProperty("activityTypes").EnumerateArray().ToDictionary(t => t.GetProperty("activityType").GetString()!);
        Assert.Equal(ActivityTypes.All, body.GetProperty("activityTypes").EnumerateArray().Select(t => t.GetProperty("activityType").GetString()));
        AssertShown(types["exercise"].GetProperty("total"), 3, 2, 1, 67);
        AssertWithheld(types["exercise"].GetProperty("days")[0]);
        AssertShown(types["exercise"].GetProperty("days")[1], 3, 2, 1, 67);
        AssertShown(types["hydration"].GetProperty("total"), 4, 3, 1, 75);
        AssertWithheld(types["sleep"].GetProperty("total"));
        Assert.All(types["sleep"].GetProperty("days").EnumerateArray(), AssertWithheld);
        AssertWithheld(types["mindfulness"].GetProperty("total"));
    }

    /// <summary>
    /// Quickstart section 3: three members' exercise today is shown, one member's sleep is withheld, and
    /// the all-types figure for today equals the exercise figure alone.
    /// </summary>
    [Fact]
    public async Task The_quickstart_example_shows_exercise_and_withholds_sleep()
    {
        var member = TestMembers.Create(factory);
        var first = Guid.NewGuid();
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "exercise", [first, Guid.NewGuid(), Guid.NewGuid()], done: 2, missed: 1);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "sleep", [first], done: 0, missed: 1);

        var body = await GetTeamAsync(member, member.TeamId, factory.Range(-6));

        var types = body.GetProperty("activityTypes").EnumerateArray().ToDictionary(t => t.GetProperty("activityType").GetString()!);
        var exerciseToday = types["exercise"].GetProperty("days")[6];
        AssertShown(exerciseToday, 3, 2, 1, 67);
        AssertWithheld(types["sleep"].GetProperty("days")[6]);
        Assert.Equal(exerciseToday.GetRawText(), body.GetProperty("days")[6].GetRawText());
        AssertShown(body.GetProperty("total"), 3, 2, 1, 67);
    }

    /// <summary>A filter selects one type: the days and the total cover that type only.</summary>
    [Fact]
    public async Task A_filter_selects_one_type()
    {
        var member = TestMembers.Create(factory);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "exercise", [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], done: 3, missed: 0);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "sleep", [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], done: 0, missed: 3);

        var body = await GetTeamAsync(member, member.TeamId, factory.Range(0, activityType: "sleep"));

        Assert.Equal("sleep", body.GetProperty("activityType").GetString());
        AssertShown(body.GetProperty("total"), 3, 0, 3, 0);
        Assert.Equal(["sleep"], body.GetProperty("activityTypes").EnumerateArray().Select(t => t.GetProperty("activityType").GetString()));
    }

    /// <summary>A team with no data is all withheld, one day per date.</summary>
    [Fact]
    public async Task A_team_with_no_data_is_all_withheld()
    {
        var member = TestMembers.Create(factory);

        var body = await GetTeamAsync(member, member.TeamId, factory.Range(-6));

        AssertWithheld(body.GetProperty("total"));
        Assert.Equal(7, body.GetProperty("days").GetArrayLength());
        Assert.All(body.GetProperty("days").EnumerateArray(), AssertWithheld);
    }

    /// <summary>Invalid fields answer <c>400</c> with data-model.md section 10's messages, before access is checked.</summary>
    [Fact]
    public async Task Invalid_fields_are_400()
    {
        var member = TestMembers.Create(factory);

        using var tooLong = await factory.GetAsync(member, InsightFactory.TeamPath(member.TeamId) + factory.Range(-90));
        using var reversed = await factory.GetAsync(member, InsightFactory.TeamPath(member.TeamId) + $"?today={factory.DayText(0)}&from={factory.DayText(0)}&to={factory.DayText(-1)}");
        using var tooOld = await factory.GetAsync(member, InsightFactory.TeamPath(member.TeamId) + factory.Range(-366, -300));
        using var otherTeam = await factory.GetAsync(member, InsightFactory.TeamPath(Guid.NewGuid()) + factory.Range(-90));

        Assert.Equal(AnalyticsRangeRules.TooLongMessage, await ErrorAsync(tooLong, "to"));
        Assert.Equal(AnalyticsRangeRules.EndBeforeStartMessage, await ErrorAsync(reversed, "to"));
        Assert.Equal(AnalyticsRangeRules.TooOldMessage, await ErrorAsync(tooOld, "from"));
        Assert.Equal(AnalyticsRangeRules.TooLongMessage, await ErrorAsync(otherTeam, "to"));
    }

    /// <summary>A team that isn't a UUID answers <c>404</c> (data-model.md section 10 <c>teamId</c>).</summary>
    [Fact]
    public async Task A_team_that_isnt_a_uuid_is_404()
    {
        var admin = TestMembers.Create(factory, role: "admin");

        using var response = await factory.GetAsync(admin, "/api/insights/teams/north" + factory.Range(-6));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    #endregion

    #region Private methods

    /// <summary>Reads a team's analytics, expecting <c>200</c> and a body matching the contract.</summary>
    private async Task<JsonElement> GetTeamAsync(TestMember member, Guid teamId, string query)
    {
        using var response = await factory.GetAsync(member, InsightFactory.TeamPath(teamId) + query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await InsightFactory.AssertMatchesContract(response, "getTeamAnalytics");
    }

    /// <summary>The first message for <paramref name="field"/> of a <c>400</c> matching the contract.</summary>
    private static async Task<string?> ErrorAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await InsightFactory.AssertMatchesContract(response, "getTeamAnalytics");
        return problem.GetProperty("errors").GetProperty(field)[0].GetString();
    }

    /// <summary>A shown figure with these values.</summary>
    private static void AssertShown(JsonElement figure, int contributors, int done, int missed, int rate)
    {
        Assert.False(figure.GetProperty("withheld").GetBoolean());
        Assert.Equal(contributors, figure.GetProperty("contributors").GetInt32());
        Assert.Equal(done, figure.GetProperty("done").GetInt32());
        Assert.Equal(missed, figure.GetProperty("missed").GetInt32());
        Assert.Equal(rate, figure.GetProperty("completionRate").GetInt32());
    }

    /// <summary>A withheld figure: every value <c>null</c>.</summary>
    private static void AssertWithheld(JsonElement figure)
    {
        Assert.True(figure.GetProperty("withheld").GetBoolean());
        foreach (var field in new[] { "contributors", "done", "missed", "completionRate" })
        {
            Assert.Equal(JsonValueKind.Null, figure.GetProperty(field).ValueKind);
        }
    }

    #endregion
}
