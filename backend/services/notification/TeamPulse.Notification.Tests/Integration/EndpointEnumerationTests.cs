using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The worker has no public API (spec US4 scenario 2, FR-023, D16): nothing reads notification
/// entries over HTTP, whatever the caller's role. Only <c>/health</c> exists.
/// </summary>
/// <param name="factory">The worker.</param>
public sealed class EndpointEnumerationTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Constants and fields

    /// <summary>Paths a reader of notifications might try.</summary>
    private static readonly string[] Paths =
    [
        "/",
        "/notifications",
        "/api/notifications",
        "/api/notification",
        "/api/notification/entries",
        "/api/notifications/me",
        "/api/notification/reminders",
        "/openapi/v1.json",
        "/swagger",
        "/metrics",
        "/_local/events",
        "/health/details",
    ];

    /// <summary>The methods tried on each path.</summary>
    private static readonly HttpMethod[] Methods = [HttpMethod.Get, HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete];

    #endregion

    #region Tests

    /// <summary>
    /// FR-023: the host's only route is <c>/health</c>, besides the platform's catch-all, which
    /// answers 404 to anything else (<c>UseTeamPulseDefaults</c>).
    /// </summary>
    [Fact]
    public void The_only_endpoint_is_health()
    {
        var routes = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Select(e => e.RoutePattern.RawText)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["/health", "{**path}"], routes);
    }

    /// <summary>US4 scenario 2: every other path answers 404, with no token and with a valid token of each role.</summary>
    /// <param name="role">The token's role, or empty for no token.</param>
    /// <returns>A task that completes when the test has run.</returns>
    [Theory]
    [InlineData("")]
    [InlineData(Roles.Employee)]
    [InlineData(Roles.Manager)]
    [InlineData(Roles.Admin)]
    public async Task Every_other_path_is_not_found(string role)
    {
        using var client = factory.CreateClient();
        var token = role.Length == 0 ? null : TestTokens.Instance.Create(role);
        foreach (var path in Paths)
        {
            foreach (var method in Methods)
            {
                using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
                if (token is not null)
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }

                using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{method} {path} as '{role}' answered {(int)response.StatusCode}");
            }
        }
    }

    #endregion
}
