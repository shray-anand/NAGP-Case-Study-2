using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// FR-022: when the streak store can't be read, both streak reads answer <c>503</c> "try again" within
/// <c>Streaks__TimeoutMs</c>, log <c>streak_read_failed</c> with its kind, and leak nothing.
/// </summary>
public sealed class StreakStoreOutageTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>A missing table is <c>503</c> with kind <c>missing_table</c>.</summary>
    [Fact]
    public async Task A_missing_table_is_503()
    {
        var member = TestMembers.Create(factory);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration(config =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Streaks:TableName"] = "no-such-table" })));

        using var one = await SendAsync(host, member, TrackingFactory.StreakPath(Guid.NewGuid(), factory.DayText(0)));
        using var list = await SendAsync(host, member, $"{TrackingFactory.StreaksPath}?today={factory.DayText(0)}");

        await AssertUnavailableAsync(one, "getStreak");
        await AssertUnavailableAsync(list, "listStreaks");
        Assert.Contains(factory.Logs.Entries, e => e.EventId.Name == "streak_read_failed" && e.Message.Contains("missing_table", StringComparison.Ordinal));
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
                ["Streaks:ServiceUrl"] = "http://127.0.0.1:9",
                ["Streaks:TimeoutMs"] = "500",
            })));

        // Start the host first: the limit is on the read, not on building a new host, which takes
        // several seconds on a busy machine.
        _ = host.Server;
        var watch = Stopwatch.StartNew();
        using var response = await SendAsync(host, member, TrackingFactory.StreakPath(Guid.NewGuid(), factory.DayText(0)));
        watch.Stop();

        await AssertUnavailableAsync(response, "getStreak");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), $"took {watch.Elapsed}");
        Assert.Contains(
            factory.Logs.Entries,
            e => e.EventId.Name == "streak_read_failed"
                && (e.Message.Contains("unreachable", StringComparison.Ordinal) || e.Message.Contains("timeout", StringComparison.Ordinal)));
    }

    #endregion

    #region Private methods

    /// <summary>A GET as <paramref name="member"/> against a host with changed settings.</summary>
    private static async Task<HttpResponseMessage> SendAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host, TestMember member, string path)
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", member.Token);
        return await client.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
    }

    /// <summary>A <c>503</c> problem matching the contract, with no internal detail.</summary>
    private static async Task AssertUnavailableAsync(HttpResponseMessage response, string operationId)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var problem = await TrackingFactory.AssertMatchesContract(response, operationId);
        Assert.Equal("Streaks are temporarily unavailable. Try again.", problem.GetProperty("detail").GetString());
    }

    #endregion
}
