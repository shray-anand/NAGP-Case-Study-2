using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>
/// FR-034: every endpoint under <c>/api/tracking</c> requires a signed-in caller, and none takes a user
/// identifier, so no request can name whose entries it wants.
/// </summary>
public sealed class EndpointEnumerationTests(TrackingFactory factory) : IClassFixture<TrackingFactory>
{
    #region Tests

    /// <summary>All four operations (two entry, two streak) are found, none allows anonymous callers, and the fallback policy requires authentication.</summary>
    [Fact]
    public void Every_endpoint_requires_a_signed_in_caller()
    {
        var endpoints = ApiEndpoints();
        var fallback = factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;

        Assert.Equal(4, endpoints.Count);
        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
        Assert.All(endpoints, e => Assert.Null(e.Metadata.GetMetadata<IAllowAnonymous>()));
    }

    /// <summary>No route or query parameter is named <c>userId</c> or <c>ownerId</c>.</summary>
    [Fact]
    public void No_endpoint_takes_a_user_identifier()
    {
        foreach (var endpoint in ApiEndpoints())
        {
            var routeNames = endpoint.RoutePattern.Parameters.Select(p => p.Name);
            var handlerNames = endpoint.Metadata.GetMetadata<MethodInfo>()?.GetParameters().Select(p => p.Name ?? string.Empty) ?? [];
            foreach (var name in routeNames.Concat(handlerNames))
            {
                Assert.False(
                    string.Equals(name, "userId", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "ownerId", StringComparison.OrdinalIgnoreCase),
                    $"{endpoint.RoutePattern.RawText} takes '{name}'");
            }
        }
    }

    #endregion

    #region Private methods

    /// <summary>The API's endpoints under <c>/api/tracking</c>, without the anonymous OpenAPI document.</summary>
    private List<RouteEndpoint> ApiEndpoints() => factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText?.StartsWith("/api/tracking", StringComparison.Ordinal) == true
            && e.RoutePattern.RawText?.Contains("/openapi/", StringComparison.Ordinal) != true)
        .ToList();

    #endregion
}
