using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Authentication;

/// <summary>Role policies and secure-by-default endpoints (FR-013).</summary>
public sealed class AuthorizationPolicyTests
{
    #region Properties

    /// <summary>Every policy paired with every role: 200 when they match, 403 otherwise.</summary>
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

    #endregion

    #region Tests

    /// <summary>
    /// A role policy admits only its own role; any other role gets a 403 problem response that is
    /// not logged as an authentication failure (FR-013).
    /// </summary>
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

    /// <summary>Secure by default: an endpoint with no policy and no public marker answers 401 to an anonymous call (FR-013).</summary>
    [Fact]
    public async Task An_endpoint_not_marked_public_rejects_anonymous_calls()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/unmarked");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>An endpoint with no role policy admits a caller with any valid token, whatever the role.</summary>
    [Fact]
    public async Task An_endpoint_not_marked_public_accepts_any_valid_token()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/unmarked", TestTokens.Instance.Create());

        app.AssertAccepted(response);
    }

    /// <summary>Only an endpoint explicitly marked anonymous admits calls without a token.</summary>
    [Fact]
    public async Task An_endpoint_marked_public_allows_anonymous_calls()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/public");

        app.AssertAccepted(response);
    }

    #endregion

    #region Private methods

    /// <summary>Starts a host with one endpoint per role policy, one with no policy and one marked public.</summary>
    private static Task<TeamPulseTestHost> StartAsync() => TeamPulseTestHost.StartAsync(api =>
    {
        api.MapGet("/employee", () => Results.Ok()).RequireAuthorization(Policies.Employee);
        api.MapGet("/manager", () => Results.Ok()).RequireAuthorization(Policies.Manager);
        api.MapGet("/admin", () => Results.Ok()).RequireAuthorization(Policies.Admin);
        api.MapGet("/unmarked", () => Results.Ok());
        api.MapGet("/public", () => Results.Ok()).AllowAnonymous();
    });

    #endregion
}
