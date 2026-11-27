using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Errors;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Errors;

/// <summary>Standard errors (data-model.md section 3, FR-015, research R4).</summary>
public sealed class ErrorHandlingTests
{
    #region Constants and fields

    /// <summary>An exception message holding a fake secret, which must never reach the response body.</summary>
    private const string SecretMessage = "connection string Server=db;Password=hunter2";

    #endregion

    #region Tests

    /// <summary>
    /// An unhandled exception becomes a standard 500 problem response with no message, type name or
    /// stack trace, and is logged exactly once (FR-015).
    /// </summary>
    [Fact]
    public async Task An_unhandled_exception_returns_500_without_internals_and_logs_once()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/boom");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("hunter2", body, StringComparison.Ordinal);
        Assert.DoesNotContain(nameof(InvalidOperationException), body, StringComparison.Ordinal);
        Assert.DoesNotContain(" at ", body, StringComparison.Ordinal);
        await AssertStandardErrorAsync(response, body, 500);

        var logged = Assert.Single(app.Logs.WithEvent(ProblemDetailsSetup.UnhandledExceptionEventName));
        Assert.IsType<InvalidOperationException>(logged.Exception);
    }

    /// <summary>A path under the API prefix that matches no route gets a standard 404 problem response (FR-015).</summary>
    [Fact]
    public async Task An_unmatched_route_returns_404_problem_details()
    {
        await using var app = await StartAsync();

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/nothing-here");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        await AssertStandardErrorAsync(response, body, 404);
    }

    /// <summary>An authentication failure uses the same standard problem response shape as every other error (FR-015).</summary>
    [Fact]
    public async Task A_401_is_a_standard_error_too()
    {
        await using var app = await TeamPulseTestHost.StartAsync(api => api.MapGet("/secure", () => Results.Ok()));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/secure");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        await AssertStandardErrorAsync(response, body, 401);
    }

    #endregion

    #region Private methods

    /// <summary>Starts a host whose anonymous <c>/boom</c> endpoint throws with <see cref="SecretMessage"/>.</summary>
    private static Task<TeamPulseTestHost> StartAsync() => TeamPulseTestHost.StartAsync(api =>
        api.MapGet("/boom", IResult () => throw new InvalidOperationException(SecretMessage)).AllowAnonymous());

    /// <summary>
    /// Asserts the standard error shape (data-model.md section 3): problem JSON with a type, title and
    /// status, the response's correlation ID and, when present, a 32-hex-digit trace ID.
    /// </summary>
    private static Task AssertStandardErrorAsync(HttpResponseMessage response, string body, int status)
    {
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.False(string.IsNullOrEmpty(root.GetProperty("type").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("title").GetString()));
        Assert.Equal(status, root.GetProperty("status").GetInt32());
        Assert.Equal(
            Assert.Single(response.Headers.GetValues("X-Correlation-ID")),
            root.GetProperty("correlationId").GetString());
        if (root.TryGetProperty("traceId", out var traceId))
        {
            Assert.Matches("^[0-9a-f]{32}$", traceId.GetString());
        }

        return Task.CompletedTask;
    }

    #endregion
}
