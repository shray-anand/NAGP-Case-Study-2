using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace TeamPulse.BuildingBlocks.Tests;

/// <summary>The <c>/health</c> endpoint that the platform defaults add to every service.</summary>
public sealed class HealthTests
{
    #region Tests

    /// <summary><c>/health</c> answers 200 to an anonymous caller, even for a worker with no public API prefix (FR-019).</summary>
    [Fact]
    public async Task Health_returns_200_without_a_token()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("test", null));
        await using var app = builder.Build();
        app.UseTeamPulseDefaults();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    #endregion
}
