using System.Net;
using TeamPulse.Identity.Tests.Integration;

namespace TeamPulse.Identity.Tests;

public sealed class HealthTests(IdentityFactory factory) : IClassFixture<IdentityFactory>
{
    [Fact]
    public async Task Health_returns_200_without_a_token()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
