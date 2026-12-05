using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TeamPulse.Insight.Tests.Integration;

/// <summary>
/// FR-012, FR-031: every endpoint under <c>/api/insights</c> needs a signed-in caller, none takes a user
/// identifier, and paths that would read a person answer <c>404</c> (tasks T016, T032).
/// </summary>
public sealed class EndpointEnumerationTests(InsightFactory factory) : IClassFixture<InsightFactory>
{
    #region Constants and fields

    /// <summary>The operations, by name.</summary>
    private static readonly string[] Operations = ["getMyAnalytics", "getTeamAnalytics"];

    #endregion

    #region Tests

    /// <summary>Both operations are served, none allows anonymous callers, and the fallback policy requires authentication.</summary>
    [Fact]
    public void Every_endpoint_requires_a_signed_in_caller()
    {
        var endpoints = ApiEndpoints();
        var fallback = factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;
        var served = endpoints.Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(Operations, served);
        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
        Assert.All(endpoints, e => Assert.Null(e.Metadata.GetMetadata<IAllowAnonymous>()));
    }

    /// <summary>Without a token, every operation answers <c>401</c>.</summary>
    [Fact]
    public async Task Without_a_token_every_operation_is_401()
    {
        foreach (var path in new[] { InsightFactory.MinePath + factory.Range(-6), InsightFactory.TeamPath(Guid.NewGuid()) + factory.Range(-6) })
        {
            using var response = await factory.GetAsync(null, path);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{path}: {(int)response.StatusCode}");
        }
    }

    /// <summary>No route or query parameter is named <c>userId</c>, <c>ownerId</c> or <c>memberId</c>.</summary>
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
                    name is not null && (name.Equals("userId", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("ownerId", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("memberId", StringComparison.OrdinalIgnoreCase)),
                    $"{endpoint.RoutePattern.RawText} takes '{name}'");
            }
        }
    }

    /// <summary>A path naming a person, an unknown path and a team that isn't a UUID answer <c>404</c>, even to an administrator.</summary>
    [Fact]
    public async Task Paths_naming_a_person_are_404()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var member = TestMembers.Create(factory);
        foreach (var path in new[]
        {
            $"/api/insights/users/{member.UserId:D}{factory.Range(-6)}",
            $"/api/insights/me/{member.UserId:D}{factory.Range(-6)}",
            $"/api/insights/teams/not-a-team{factory.Range(-6)}",
            $"/api/insights/teams/{member.TeamId:D}/members{factory.Range(-6)}",
        })
        {
            using var response = await factory.GetAsync(admin, path);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{path}: {(int)response.StatusCode}");
        }
    }

    #endregion

    #region Private methods

    /// <summary>The API's endpoints under <c>/api/insights</c>, without the anonymous OpenAPI document.</summary>
    private List<RouteEndpoint> ApiEndpoints() => factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText?.StartsWith("/api/insights", StringComparison.Ordinal) == true
            && e.RoutePattern.RawText?.Contains("/openapi/", StringComparison.Ordinal) != true)
        .ToList();

    #endregion
}
