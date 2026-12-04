using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// Research R9, data-model.md section 12: when a store can't be read, both operations answer <c>503</c>
/// <c>AnalyticsUnavailable</c> within the timeout, log <c>analytics_read_failed</c> with its kind, and the
/// body holds no internal detail (tasks T016, T032).
/// </summary>
public sealed class StoreOutageTests(InsightFactory factory) : IClassFixture<InsightFactory>
{
    #region Tests

    /// <summary>A missing member table is <c>503</c> with kind <c>missing_table</c>.</summary>
    [Fact]
    public async Task A_missing_user_table_is_503()
    {
        var member = TestMembers.Create(factory);
        using var host = WithSettings(new() { ["UserDaily:TableName"] = "no-such-table" });

        using var response = await GetAsync(host, member, InsightFactory.MinePath + factory.Range(-6));

        await AssertUnavailableAsync(response, "getMyAnalytics");
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "analytics_read_failed" && Equals(e["kind"], "missing_table"));
    }

    /// <summary>An unreachable member store is <c>503</c> within the timeout, with kind <c>unreachable</c> or <c>timeout</c>.</summary>
    [Fact]
    public async Task An_unreachable_user_store_is_503_within_the_timeout()
    {
        var member = TestMembers.Create(factory);
        // Nothing listens on port 9.
        using var host = WithSettings(new() { ["UserDaily:ServiceUrl"] = "http://127.0.0.1:9", ["UserDaily:TimeoutMs"] = "500" });
        // Start the host first, so the time measured is the request's alone: under a full solution run,
        // starting a host can take longer than the limit by itself.
        _ = host.Server;

        var watch = Stopwatch.StartNew();
        using var response = await GetAsync(host, member, InsightFactory.MinePath + factory.Range(-6));
        watch.Stop();

        await AssertUnavailableAsync(response, "getMyAnalytics");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "analytics_read_failed" && (Equals(e["kind"], "unreachable") || Equals(e["kind"], "timeout")));
    }

    /// <summary>An unreachable team store is <c>503</c> for the team read, while own analytics still work.</summary>
    [Fact]
    public async Task An_unreachable_team_store_is_503()
    {
        var member = TestMembers.Create(factory);
        using var host = WithSettings(new() { ["TeamDaily:ServiceUrl"] = "http://127.0.0.1:9", ["TeamDaily:TimeoutMs"] = "500" });

        using var team = await GetAsync(host, member, InsightFactory.TeamPath(member.TeamId) + factory.Range(-6));
        using var mine = await GetAsync(host, member, InsightFactory.MinePath + factory.Range(-6));

        await AssertUnavailableAsync(team, "getTeamAnalytics");
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
    }

    #endregion

    #region Private methods

    /// <summary>A host with changed settings.</summary>
    private WebApplicationFactory<Program> WithSettings(Dictionary<string, string?> settings) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(settings)));

    /// <summary>A GET as <paramref name="member"/> against a host with changed settings.</summary>
    private static async Task<HttpResponseMessage> GetAsync(WebApplicationFactory<Program> host, TestMember member, string path)
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", member.Token);
        return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
    }

    /// <summary>A <c>503</c> problem matching the contract, saying to try again, with no internal detail.</summary>
    private static async Task AssertUnavailableAsync(HttpResponseMessage response, string operationId)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await InsightFactory.AssertMatchesContract(response, operationId);
        Assert.Equal("Analytics are temporarily unavailable. Try again.", problem.GetProperty("detail").GetString());
        var text = problem.GetRawText();
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", text, StringComparison.Ordinal);
    }

    #endregion
}
