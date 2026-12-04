using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// FR-001, FR-031, SC-005: every endpoint under <c>/api/challenges</c> needs a signed-in caller, none takes a
/// user identifier, and creating and deleting are refused to members and managers by the service itself,
/// leaving nothing created or deleted.
/// </summary>
public sealed class EndpointEnumerationTests(ChallengeFactory factory) : IClassFixture<ChallengeFactory>
{
    #region Constants and fields

    /// <summary>The operations served so far, by name.</summary>
    private static readonly string[] Operations =
    [
        "createChallenge",
        "deleteChallenge",
        "getChallenge",
        "getLeaderboard",
        "getMyBadges",
        "getMyProgress",
        "joinChallenge",
        "listChallenges",
    ];

    #endregion

    #region Tests

    /// <summary>Every operation is found, none allows anonymous callers, and the fallback policy requires authentication.</summary>
    [Fact]
    public void Every_endpoint_requires_a_signed_in_caller()
    {
        var endpoints = ApiEndpoints();
        var fallback = factory.Services.GetRequiredService<IOptions<AuthorizationOptions>>().Value.FallbackPolicy;

        var served = endpoints.Select(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(Operations.Where(served.Contains), served);
        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, r => r is Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
        Assert.All(endpoints, e => Assert.Null(e.Metadata.GetMetadata<IAllowAnonymous>()));
    }

    /// <summary>Without a token, every operation answers <c>401</c>.</summary>
    [Fact]
    public async Task Without_a_token_every_operation_is_401()
    {
        var id = Guid.NewGuid();
        var requests = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}"),
            (HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}"),
            (HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{id}?today={factory.DayText(0)}"),
            (HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{id}"),
            (HttpMethod.Put, $"{ChallengeFactory.ChallengesPath}/{id}/enrollment?today={factory.DayText(0)}"),
            (HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{id}/progress"),
            (HttpMethod.Get, $"{ChallengeFactory.ChallengesPath}/{id}/leaderboard?today={factory.DayText(0)}"),
            (HttpMethod.Get, ChallengeFactory.BadgesPath),
        };

        foreach (var (method, path) in requests)
        {
            // A JSON body on the POST: without one, content-type matching answers 404 before authorization.
            using var response = await factory.SendAsync(null, method, path, method == HttpMethod.Post ? new { } : null);
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path}: {(int)response.StatusCode}");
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

    /// <summary>FR-001, FR-031: members and managers get <c>403</c> on create, through the service directly, and nothing is created.</summary>
    [Fact]
    public async Task Members_and_managers_cannot_create()
    {
        var before = await factory.WithDbAsync(db => db.Challenges.CountAsync(TestContext.Current.CancellationToken));

        foreach (var role in new[] { "employee", "manager" })
        {
            var caller = TestMembers.Create(factory, role: role);
            using var response = await factory.SendAsync(
                caller, HttpMethod.Post, $"{ChallengeFactory.ChallengesPath}?today={factory.DayText(0)}", factory.NewChallengeBody());

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            await ChallengeFactory.AssertMatchesContract(response, "createChallenge");
        }

        Assert.Equal(before, await factory.WithDbAsync(db => db.Challenges.CountAsync(TestContext.Current.CancellationToken)));
    }

    /// <summary>FR-003, FR-031: members and managers get <c>403</c> on delete, and the challenge remains.</summary>
    [Fact]
    public async Task Members_and_managers_cannot_delete()
    {
        var admin = TestMembers.Create(factory, role: "admin");
        var challenge = await factory.CreateChallengeAsync(admin);

        foreach (var role in new[] { "employee", "manager" })
        {
            var caller = TestMembers.Create(factory, role: role);
            using var response = await factory.SendAsync(caller, HttpMethod.Delete, $"{ChallengeFactory.ChallengesPath}/{challenge.Id}");

            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            await ChallengeFactory.AssertMatchesContract(response, "deleteChallenge");
        }

        Assert.True(await factory.WithDbAsync(db => db.Challenges.AnyAsync(c => c.Id == challenge.Id, TestContext.Current.CancellationToken)));
    }

    /// <summary>A manager's request for an invalid challenge is still <c>403</c>: nothing about it is evaluated.</summary>
    [Fact]
    public async Task The_role_is_checked_before_the_fields()
    {
        var manager = TestMembers.Create(factory, role: "manager");

        using var response = await factory.SendAsync(manager, HttpMethod.Post, ChallengeFactory.ChallengesPath, new { name = string.Empty });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    #endregion

    #region Private methods

    /// <summary>The API's endpoints under <c>/api/challenges</c>, without the anonymous OpenAPI document.</summary>
    private List<RouteEndpoint> ApiEndpoints() => factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
        .OfType<RouteEndpoint>()
        .Where(e => e.RoutePattern.RawText?.StartsWith("/api/challenges", StringComparison.Ordinal) == true
            && e.RoutePattern.RawText?.Contains("/openapi/", StringComparison.Ordinal) != true)
        .ToList();

    #endregion
}
