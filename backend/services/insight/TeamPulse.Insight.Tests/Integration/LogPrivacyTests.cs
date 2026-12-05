using System.Net;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// FR-032, SC-007 and constitution Principle I (task T032): a team read logs <c>team_analytics_read</c>, a
/// refusal <c>team_analytics_refused</c>, each with <c>teamId</c> only (data-model.md section 12
/// <c>LogEvent</c>); no Insight log entry holds a member ID, an activity type, a date or a token.
/// </summary>
public sealed class LogPrivacyTests(InsightFactory factory) : IClassFixture<InsightFactory>
{
    #region Constants and fields

    /// <summary>The structured fields each catalog event carries.</summary>
    private static readonly Dictionary<string, string[]> AllowedFields = new(StringComparer.Ordinal)
    {
        ["team_analytics_read"] = ["teamId"],
        ["team_analytics_refused"] = ["teamId"],
        ["analytics_read_failed"] = ["kind"],
    };

    #endregion

    #region Tests

    /// <summary>A read and a refusal each log their event, with <c>teamId</c> only.</summary>
    [Fact]
    public async Task Team_reads_and_refusals_log_the_team_only()
    {
        var member = TestMembers.Create(factory);
        var other = Guid.NewGuid();

        using var read = await factory.GetAsync(member, InsightFactory.TeamPath(member.TeamId) + factory.Range(-6));
        using var refused = await factory.GetAsync(member, InsightFactory.TeamPath(other) + factory.Range(-6));

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "team_analytics_read" && Equals(e["teamId"], member.TeamId));
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "team_analytics_refused" && Equals(e["teamId"], other));
        foreach (var entry in factory.Logs.Entries.Where(e => e.EventId.Name is { } name && AllowedFields.ContainsKey(name)))
        {
            var fields = entry.State.Select(p => p.Key).Where(k => k != "{OriginalFormat}").Order(StringComparer.Ordinal).ToArray();
            Assert.Equal(AllowedFields[entry.EventId.Name!], fields);
        }
    }

    /// <summary>
    /// After own and team reads over seeded data, no Insight entry's message or fields hold a member ID, a
    /// type or a date. The platform's request scope (<c>callerId</c>) is left out: it names the caller, not
    /// whose data was read.
    /// </summary>
    [Fact]
    public async Task Insight_entries_hold_no_member_data()
    {
        var member = TestMembers.Create(factory);
        var teammates = new[] { member.UserId, Guid.NewGuid(), Guid.NewGuid() };
        await AnalyticsSeed.MemberDayAsync(factory, member.UserId, factory.Day(0), "sleep", done: 1, missed: 0);
        await AnalyticsSeed.BucketAsync(factory, member.TeamId, factory.Day(0), "sleep", teammates, done: 2, missed: 1);

        using var mine = await factory.GetAsync(member, InsightFactory.MinePath + factory.Range(-6, activityType: "sleep"));
        using var team = await factory.GetAsync(member, InsightFactory.TeamPath(member.TeamId) + factory.Range(-6, activityType: "sleep"));

        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Equal(HttpStatusCode.OK, team.StatusCode);
        var insight = factory.Logs.Entries.Where(e => e.Category.StartsWith("TeamPulse.Insight", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(insight);
        foreach (var entry in insight)
        {
            var text = string.Join('\n', entry.State.Select(p => $"{p.Key}={p.Value}").Prepend(entry.Message));
            Assert.All(teammates, id => Assert.DoesNotContain(id.ToString(), text, StringComparison.OrdinalIgnoreCase));
            Assert.All(ActivityTypes.All, type => Assert.DoesNotContain(type, text, StringComparison.Ordinal));
            Assert.DoesNotContain(factory.DayText(0), text, StringComparison.Ordinal);
        }

        Assert.Empty(factory.Scan.FindLeaks(factory.Logs.Entries, []));
    }

    #endregion
}
