using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// The privacy matrix (FR-009, FR-012, FR-031, SC-006, SC-007, constitution Principle I, task T032): every
/// role against both operations; one identical <c>403</c> for an existing and an unknown team; no team
/// response holds a UUID but the team's, nor a figure for a bucket under 3; every combined figure is the
/// sum of the shown buckets it covers; and a manager's own analytics are only their own.
/// </summary>
public sealed partial class PrivacyMatrixTests(InsightFactory factory) : IClassFixture<InsightFactory>
{
    #region Tests

    /// <summary>Each role reads the teams it may and gets <c>403</c> for the others.</summary>
    [Fact]
    public async Task Each_role_reads_only_the_teams_it_may()
    {
        var employee = TestMembers.Create(factory);
        var managed = Guid.NewGuid();
        var manager = TestMembers.Create(factory, role: "manager", managedTeamId: managed);
        var admin = TestMembers.Create(factory, role: "admin");
        var other = Guid.NewGuid();

        var cases = new (TestMember Caller, Guid Team, HttpStatusCode Status)[]
        {
            (employee, employee.TeamId, HttpStatusCode.OK),
            (employee, managed, HttpStatusCode.Forbidden),
            (employee, other, HttpStatusCode.Forbidden),
            (manager, manager.TeamId, HttpStatusCode.OK),
            (manager, managed, HttpStatusCode.OK),
            (manager, other, HttpStatusCode.Forbidden),
            (admin, admin.TeamId, HttpStatusCode.OK),
            (admin, managed, HttpStatusCode.OK),
            (admin, other, HttpStatusCode.OK),
        };
        foreach (var (caller, team, status) in cases)
        {
            using var response = await factory.GetAsync(caller, InsightFactory.TeamPath(team) + factory.Range(-6));
            Assert.True(response.StatusCode == status, $"{caller.Role} on {team}: {(int)response.StatusCode}, expected {(int)status}");
            await InsightFactory.AssertMatchesContract(response, "getTeamAnalytics");
        }

        foreach (var caller in new[] { employee, manager, admin })
        {
            using var mine = await factory.GetAsync(caller, InsightFactory.MinePath + factory.Range(-6));
            Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        }
    }

    /// <summary>An existing team with data and an unknown team give the same <c>403</c> problem.</summary>
    [Fact]
    public async Task Existing_and_unknown_teams_give_one_identical_refusal()
    {
        var employee = TestMembers.Create(factory);
        var existing = TestMembers.Create(factory);
        await AnalyticsSeed.BucketAsync(factory, existing.TeamId, factory.Day(0), "exercise", [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], done: 3, missed: 0);

        var known = await RefusalAsync(employee, existing.TeamId);
        var unknown = await RefusalAsync(employee, Guid.NewGuid());

        Assert.Equal(known, unknown);
        Assert.Contains("You can't view this team's analytics.", known, StringComparison.Ordinal);
    }

    /// <summary>
    /// A team response holds no UUID but the team's, shows no bucket under 3, and every combined figure
    /// equals the sum of the shown buckets it covers.
    /// </summary>
    [Fact]
    public async Task Team_figures_reveal_nobody()
    {
        var manager = TestMembers.Create(factory, role: "manager");
        var members = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        var seeds = new (int Day, string Type, Guid[] Contributors, int Done, int Missed)[]
        {
            (0, "exercise", members[..3], 2, 1),
            (0, "sleep", members[..2], 2, 0),
            (-1, "exercise", members[1..5], 3, 1),
            (-1, "hydration", members[..1], 0, 1),
            (-2, "mindfulness", members, 4, 1),
            (-3, "nutrition", members[2..4], 1, 1),
        };
        foreach (var seed in seeds)
        {
            await AnalyticsSeed.BucketAsync(factory, manager.TeamId, factory.Day(seed.Day), seed.Type, seed.Contributors, seed.Done, seed.Missed);
        }

        using var response = await factory.GetAsync(manager, InsightFactory.TeamPath(manager.TeamId) + factory.Range(-6));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await InsightFactory.AssertMatchesContract(response, "getTeamAnalytics");

        var uuids = UuidPattern().Matches(body.GetRawText()).Select(m => Guid.Parse(m.Value)).Distinct().ToList();
        Assert.Equal([manager.TeamId], uuids);

        var buckets = new Dictionary<(string Date, string Type), JsonElement>();
        foreach (var type in body.GetProperty("activityTypes").EnumerateArray())
        {
            var name = type.GetProperty("activityType").GetString()!;
            foreach (var day in type.GetProperty("days").EnumerateArray())
            {
                buckets[(day.GetProperty("date").GetString()!, name)] = day;
            }

            AssertSum(type.GetProperty("total"), type.GetProperty("days").EnumerateArray());
        }

        foreach (var seed in seeds.Where(s => s.Contributors.Length < 3))
        {
            Assert.True(buckets[(factory.DayText(seed.Day), seed.Type)].GetProperty("withheld").GetBoolean());
        }

        foreach (var day in body.GetProperty("days").EnumerateArray())
        {
            var date = day.GetProperty("date").GetString()!;
            AssertSum(day, buckets.Where(b => b.Key.Date == date).Select(b => b.Value));
        }

        AssertSum(body.GetProperty("total"), buckets.Values);
    }

    /// <summary>A manager's own analytics hold only their own items, not their team's or anybody else's.</summary>
    [Fact]
    public async Task A_managers_own_analytics_are_only_their_own()
    {
        var manager = TestMembers.Create(factory, role: "manager");
        var report = TestMembers.TeammateOf(factory, manager);
        await AnalyticsSeed.MemberDayAsync(factory, manager.UserId, factory.Day(0), "exercise", done: 1, missed: 0);
        await AnalyticsSeed.MemberDayAsync(factory, report.UserId, factory.Day(0), "exercise", done: 0, missed: 5);
        await AnalyticsSeed.BucketAsync(factory, manager.TeamId, factory.Day(0), "exercise", [manager.UserId, report.UserId, Guid.NewGuid()], done: 7, missed: 7);

        using var response = await factory.GetAsync(manager, InsightFactory.MinePath + factory.Range(0));
        var body = await InsightFactory.AssertMatchesContract(response, "getMyAnalytics");

        var total = body.GetProperty("total");
        Assert.Equal(1, total.GetProperty("done").GetInt32());
        Assert.Equal(0, total.GetProperty("missed").GetInt32());
        Assert.DoesNotContain(report.UserId.ToString(), body.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(manager.UserId.ToString(), body.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    #endregion

    #region Private methods

    /// <summary>A <c>403</c> problem, without the fields that differ per request.</summary>
    private async Task<string> RefusalAsync(TestMember caller, Guid teamId)
    {
        using var response = await factory.GetAsync(caller, InsightFactory.TeamPath(teamId) + factory.Range(-6), correlationId: "privacy-matrix");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await InsightFactory.AssertMatchesContract(response, "getTeamAnalytics");
        var kept = problem.EnumerateObject()
            .Where(p => p.Name is not ("traceId" or "instance"))
            .Select(p => $"{p.Name}={p.Value.GetRawText()}");
        return string.Join('\n', kept);
    }

    /// <summary>A combined figure equals the sums of the shown figures it covers, and is withheld when none is shown.</summary>
    private static void AssertSum(JsonElement combined, IEnumerable<JsonElement> parts)
    {
        var shown = parts.Where(p => !p.GetProperty("withheld").GetBoolean()).ToList();
        Assert.Equal(shown.Count == 0, combined.GetProperty("withheld").GetBoolean());
        if (shown.Count == 0)
        {
            return;
        }

        Assert.Equal(shown.Sum(p => p.GetProperty("done").GetInt32()), combined.GetProperty("done").GetInt32());
        Assert.Equal(shown.Sum(p => p.GetProperty("missed").GetInt32()), combined.GetProperty("missed").GetInt32());
        Assert.True(combined.GetProperty("contributors").GetInt32() >= 3);
    }

    /// <summary>A UUID in any letter case.</summary>
    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex UuidPattern();

    #endregion
}
