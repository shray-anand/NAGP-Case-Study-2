using System.Net;
using TeamPulse.Notification.Tests.Integration;

namespace TeamPulse.Notification.Tests;

/// <summary>The service's health check (platform foundation FR-019), run against the in-memory host.</summary>
public sealed class HealthTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>Platform foundation FR-019: the health check answers 200 without a token.</summary>
    [Fact]
    public async Task Health_returns_200_without_a_token()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    #endregion
}
