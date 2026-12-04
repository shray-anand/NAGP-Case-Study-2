using System.Net;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// FR-032, SC-007 and constitution Principle I: after create, list, get, join and delete, no log entry and
/// no event holds a challenge name, a description or a token, and each catalog log event carries exactly
/// its fields from data-model.md section 16.
/// </summary>
public sealed class LogPrivacyTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Constants and fields

    /// <summary>The structured fields each catalog event may carry.</summary>
    private static readonly Dictionary<string, string[][]> AllowedFields = new(StringComparer.Ordinal)
    {
        ["challenge_created"] = [["challengeId"]],
        ["challenge_deleted"] = [["challengeId"]],
        ["challenge_delete_refused"] = [["challengeId"]],
        ["challenge_joined"] = [["challengeId", "enrollmentId"]],
        ["challenge_join_refused"] = [["challengeId", "reason"]],
        ["progress_read_failed"] = [["kind"]],
        ["event_published"] = [["correlationId", "detailType", "eventId"]],
        ["event_publish_failed"] = [["attempts", "detailType", "errorCode", "eventId"], ["attempts", "batchSize", "detailType", "errorCode"]],
    };

    #endregion

    #region Tests

    /// <summary>A full flow leaves no name, description or token in any log entry or event.</summary>
    [Fact]
    public async Task A_full_flow_leaks_no_name_description_or_token()
    {
        await RunFlowAsync();

        Assert.Empty(factory.Scan.FindLeaks(factory.Logs.Entries, factory.Bus.Entries));
    }

    /// <summary>Each catalog event carries exactly its listed fields.</summary>
    [Fact]
    public async Task Catalog_events_carry_exactly_their_fields()
    {
        await RunFlowAsync();

        var catalog = factory.Logs.Entries.Where(e => e.EventId.Name is { } name && AllowedFields.ContainsKey(name)).ToList();
        foreach (var name in new[] { "challenge_created", "challenge_deleted", "challenge_delete_refused", "challenge_joined", "challenge_join_refused" })
        {
            Assert.Contains(catalog, e => e.EventId.Name == name);
        }

        foreach (var entry in catalog)
        {
            var fields = entry.State.Select(p => p.Key).Where(k => k != "{OriginalFormat}").Order(StringComparer.Ordinal).ToArray();
            Assert.Contains(AllowedFields[entry.EventId.Name!], allowed => allowed.SequenceEqual(fields));
        }
    }

    #endregion

    #region Private methods

    /// <summary>Create, list, get, join (new, repeat, closed, unknown), and delete (refused and done).</summary>
    private async Task RunFlowAsync()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        var joined = await factory.CreateChallengeAsync(admin);
        var empty = await factory.CreateChallengeAsync(admin, startInDays: 3);
        var closing = await factory.CreateChallengeAsync(admin, days: 3, target: 3);

        using var list = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}");
        using var get = await factory.SendAsync(member, HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{joined.Id}?today={factory.DayText(0)}");
        using var join = await factory.JoinAsync(member, joined.Id);
        using var repeat = await factory.JoinAsync(member, joined.Id);
        using var unknown = await factory.JoinAsync(member, Guid.NewGuid());
        HttpResponseMessage closed;
        factory.Clock.ShiftDays(1);
        try
        {
            closed = await factory.JoinAsync(member, closing.Id);
        }
        finally
        {
            factory.Clock.ShiftDays(0);
        }

        using (closed)
        {
            Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        }

        using var refused = await factory.SendAsync(admin, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{joined.Id}");
        using var deleted = await factory.SendAsync(admin, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{empty.Id}");
        await factory.Bus.WaitForAsync(all => all.Any(e => e.Detail.Contains(joined.Id.ToString(), StringComparison.Ordinal)), TimeSpan.FromSeconds(10));

        Assert.Equal(HttpStatusCode.Created, join.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    #endregion
}
