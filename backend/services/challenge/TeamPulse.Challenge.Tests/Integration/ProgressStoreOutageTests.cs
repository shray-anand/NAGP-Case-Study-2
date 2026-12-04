using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// FR-021: when the progress store can't be read, <c>getMyProgress</c>, <c>getLeaderboard</c> and
/// <c>getMyBadges</c> answer <c>503</c> "try again" within <c>Progress__TimeoutMs</c>, log
/// <c>progress_read_failed</c> with its kind, and the relational operations still work.
/// </summary>
public sealed class ProgressStoreOutageTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Tests

    /// <summary>A missing table is <c>503</c> with kind <c>missing_table</c> on all three reads; the list still works.</summary>
    [Fact]
    public async Task A_missing_table_is_503()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var challenge = await factory.CreateChallengeAsync(admin);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Progress:TableName"] = "no-such-table" })));

        using var progress = await SendAsync(host, admin, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/progress");
        using var leaderboard = await SendAsync(host, admin, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}/leaderboard?today={factory.DayText(0)}");
        using var badges = await SendAsync(host, admin, ChallengeFactory.BadgesPath);
        using var list = await SendAsync(host, admin, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}");

        await AssertUnavailableAsync(progress, "getMyProgress");
        await AssertUnavailableAsync(leaderboard, "getLeaderboard");
        await AssertUnavailableAsync(badges, "getMyBadges");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "progress_read_failed" && Equals(e["kind"], "missing_table"));
    }

    /// <summary>An unreachable store is <c>503</c> within the timeout, with kind <c>unreachable</c> or <c>timeout</c>.</summary>
    [Fact]
    public async Task An_unreachable_store_is_503_within_the_timeout()
    {
        var member = TestMembers.Create(factory);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Nothing listens on port 9.
                ["Progress:ServiceUrl"] = "http://127.0.0.1:9",
                ["Progress:TimeoutMs"] = "500",
            })));

        var watch = Stopwatch.StartNew();
        using var response = await SendAsync(host, member, $"{ChallengeFactory.ChallengesPath}/{Guid.NewGuid()}/progress");
        watch.Stop();

        await AssertUnavailableAsync(response, "getMyProgress");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "progress_read_failed" && (Equals(e["kind"], "unreachable") || Equals(e["kind"], "timeout")));
    }

    #endregion

    #region Private methods

    /// <summary>A GET as <paramref name="member"/> against a host with changed settings.</summary>
    private static async Task<HttpResponseMessage> SendAsync(WebApplicationFactory<Program> host, TestMember member, string path)
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", member.Token);
        return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
    }

    /// <summary>A <c>503</c> problem matching the contract, saying to try again, with no internal detail.</summary>
    private static async Task AssertUnavailableAsync(HttpResponseMessage response, string operationId)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await ChallengeFactory.AssertMatchesContract(response, operationId);
        Assert.EndsWith("temporarily unavailable. Try again.", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    #endregion
}
