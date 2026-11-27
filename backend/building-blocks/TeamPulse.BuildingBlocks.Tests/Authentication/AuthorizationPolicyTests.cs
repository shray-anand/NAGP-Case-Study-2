using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Authentication;

/// <summary>Role policies and secure-by-default endpoints (FR-013).</summary>
public sealed class AuthorizationPolicyTests
{
    private static Task<TeamPulseTestHost> StartAsync() => TeamPulseTestHost.StartAsync(api =>
    {
        api.MapGet("/employee", () => Results.Ok()).RequireAuthorization(Policies.Employee);
        api.MapGet("/manager", () => Results.Ok()).RequireAuthorization(Policies.Manager);
        api.MapGet("/admin", () => Results.Ok()).RequireAuthorization(Policies.Admin);
        api.MapGet("/unmarked", () => Results.Ok());
        api.MapGet("/public", () => Results.Ok()).AllowAnonymous();
    });

    public static TheoryData<string, string, HttpStatusCode> RoleMatrix
    {
        get
        {
            var data = new TheoryData<string, string, HttpStatusCode>();
            string[] roles = [Roles.Employee, Roles.Manager, Roles.Admin];
            foreach (var policy in roles)
            {
                foreach (var role in roles)
                {
                    data.Add(policy, role, policy == role ? HttpStatusCode.OK : HttpStatusCode.Forbidden);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(RoleMatrix))]
    public async Task A_role_policy_allows_only_its_role(string policy, string role, HttpStatusCode expected)
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/{policy}", TestTokens.Instance.Create(role));

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
        {
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            // A 403 is an authorization decision, not an authentication failure.
            Assert.Empty(app.Logs.WithEvent(AuthFailureReasons.EventName));
        }
    }

    [Fact]
    public async Task An_endpoint_not_marked_public_rejects_anonymous_calls()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/unmarked");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_endpoint_not_marked_public_accepts_any_valid_token()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/unmarked", TestTokens.Instance.Create());

        app.AssertAccepted(response);
    }

    [Fact]
    public async Task An_endpoint_marked_public_allows_anonymous_calls()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/public");

        app.AssertAccepted(response);
    }
}
