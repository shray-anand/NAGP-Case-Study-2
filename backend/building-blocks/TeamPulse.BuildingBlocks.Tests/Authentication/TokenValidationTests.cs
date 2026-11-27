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
    private const string SecurePath = TeamPulseTestHost.Prefix + "/secure";

    private static Task<TeamPulseTestHost> StartAsync() =>
        TeamPulseTestHost.StartAsync(api => api.MapGet("/secure", (CallerContext caller) => Results.Ok(caller)));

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

    [Fact]
    public async Task A_missing_token_is_rejected_as_missing_token()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync(SecurePath);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var failure = Assert.Single(app.Logs.WithEvent(AuthFailureReasons.EventName));
        Assert.Equal(AuthFailureReasons.MissingToken, failure["reason"]);
    }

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

    [Fact]
    public async Task A_token_expired_within_the_clock_tolerance_is_accepted()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync(SecurePath, TestTokens.Instance.CreateExpiredWithinTolerance());

        app.AssertAccepted(response);
    }

    [Fact]
    public async Task A_valid_token_never_appears_in_the_logs()
    {
        await using var app = await StartAsync();
        var token = TestTokens.Instance.Create();

        using var response = await app.GetAsync(SecurePath, token);

        app.AssertAccepted(response);
        Assert.DoesNotContain(app.Logs.Entries, e => e.AllText.Contains(token, StringComparison.Ordinal));
    }
}
