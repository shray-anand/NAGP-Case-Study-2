using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Authentication;

/// <summary>Token validation and the auth_failed event (data-model.md section 1, FR-012 to FR-014, SC-004).</summary>
public sealed class TokenValidationTests
{
    #region Constants and fields

    /// <summary>The endpoint that needs a valid token and echoes the resolved caller.</summary>
    private const string SecurePath = TeamPulseTestHost.Prefix + "/secure";

    #endregion

    #region Tests

    /// <summary>
    /// Every token defect gets a 401 problem response and exactly one <c>auth_failed</c> event with
    /// its catalog reason, and the token itself is never logged (FR-012, FR-014, SC-004).
    /// </summary>
    [Theory]
    [MemberData(nameof(TestTokens.Defects), MemberType = typeof(TestTokens))]
    public async Task A_defective_token_is_rejected_with_one_auth_failed_event(string defect, string expectedReason)
    {
        await using var app = await StartAsync();
        var token = TestTokens.Instance.CreateDefect(defect);

        using var response = await app.GetAsync(SecurePath, token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var failure = Assert.Single(app.Logs.WithEvent(AuthFailureReasons.EventName));
        Assert.Equal(expectedReason, failure["reason"]);
        Assert.DoesNotContain(app.Logs.Entries, e => e.AllText.Contains(token, StringComparison.Ordinal));
    }

    /// <summary>A request with no token gets a 401 and one <c>auth_failed</c> event with the <c>missing_token</c> reason (FR-014).</summary>
    [Fact]
    public async Task A_missing_token_is_rejected_as_missing_token()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync(SecurePath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var failure = Assert.Single(app.Logs.WithEvent(AuthFailureReasons.EventName));
        Assert.Equal(AuthFailureReasons.MissingToken, failure["reason"]);
    }

    /// <summary>
    /// A valid token for each role resolves to the matching caller context, with a managed team only
    /// for a manager, and logs no authentication failure (FR-013).
    /// </summary>
    [Theory]
    [InlineData(Roles.Employee, null)]
    [InlineData(Roles.Manager, "team-1")]
    [InlineData(Roles.Admin, null)]
    public async Task A_valid_token_exposes_the_caller_context(string role, string? managedTeamId)
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync(SecurePath, TestTokens.Instance.Create(role));

        app.AssertAccepted(response);
        var caller = await response.Content.ReadFromJsonAsync<CallerContext>(TestContext.Current.CancellationToken);
        Assert.Equal(new CallerContext("user-123", role, "team-1", managedTeamId), caller);
        Assert.Empty(app.Logs.WithEvent(AuthFailureReasons.EventName));
    }

    /// <summary>A token that expired 30 seconds ago is still accepted, inside the 60-second clock tolerance.</summary>
    [Fact]
    public async Task A_token_expired_within_the_clock_tolerance_is_accepted()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync(SecurePath, TestTokens.Instance.CreateExpiredWithinTolerance());

        app.AssertAccepted(response);
    }

    /// <summary>An accepted request never writes its bearer token into any log entry (SC-004).</summary>
    [Fact]
    public async Task A_valid_token_never_appears_in_the_logs()
    {
        await using var app = await StartAsync();
        var token = TestTokens.Instance.Create();

        using var response = await app.GetAsync(SecurePath, token);

        app.AssertAccepted(response);
        Assert.DoesNotContain(app.Logs.Entries, e => e.AllText.Contains(token, StringComparison.Ordinal));
    }

    #endregion

    #region Private methods

    /// <summary>Starts a host whose secure endpoint returns the caller context it resolved.</summary>
    private static Task<TeamPulseTestHost> StartAsync() =>
        TeamPulseTestHost.StartAsync(api => api.MapGet("/secure", (CallerContext caller) => Results.Ok(caller)));

    #endregion
}
