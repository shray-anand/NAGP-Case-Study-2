using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Application;

/// <summary>
/// Each failure kind maps to one status with the standard problem body
/// (specs/003-habits-activity-logging research R2).
/// </summary>
public sealed class FailureResultsTests
{
    #region Tests

    /// <summary>Every failure kind answers its status, with <c>correlationId</c> and <c>traceId</c> in the body, and <c>errors</c> for validation.</summary>
    /// <param name="kind">The failure kind, by name.</param>
    /// <param name="status">The expected status.</param>
    [Theory]
    [InlineData(nameof(FailureKind.Validation), 400)]
    [InlineData(nameof(FailureKind.Unauthorized), 401)]
    [InlineData(nameof(FailureKind.Forbidden), 403)]
    [InlineData(nameof(FailureKind.NotFound), 404)]
    [InlineData(nameof(FailureKind.Conflict), 409)]
    [InlineData(nameof(FailureKind.Unavailable), 503)]
    public async Task Each_kind_maps_to_its_status_with_the_standard_body(string kind, int status)
    {
        var failure = Enum.Parse<FailureKind>(kind) switch
        {
            FailureKind.Validation => Failure.Validation("name", "Enter a name."),
            FailureKind.Unauthorized => Failure.Unauthorized(),
            FailureKind.Forbidden => Failure.Forbidden("Only the owner can change this."),
            FailureKind.NotFound => Failure.NotFound(),
            FailureKind.Conflict => Failure.Conflict("It changed."),
            _ => Failure.Unavailable("Try again."),
        };
        await using var app = await TeamPulseTestHost.StartAsync(api =>
            api.MapGet("/fail", () => failure.ToHttpResult()).AllowAnonymous());

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/fail", headers: ("X-Correlation-ID", "failure-test-1"));
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = body.RootElement;

        Assert.Equal((HttpStatusCode)status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(status, root.GetProperty("status").GetInt32());
        Assert.Equal("failure-test-1", root.GetProperty("correlationId").GetString());
        Assert.Matches("^[0-9a-f]{32}$", root.GetProperty("traceId").GetString());
        if (status == 400)
        {
            Assert.Equal("Enter a name.", root.GetProperty("errors").GetProperty("name")[0].GetString());
        }
        else if (failure.Detail is { } detail)
        {
            Assert.Equal(detail, root.GetProperty("detail").GetString());
        }
    }

    /// <summary><see cref="FailureResults.StatusCode"/> covers every kind, so a new kind can't silently become 400.</summary>
    [Fact]
    public void Every_kind_has_a_distinct_status()
    {
        var statuses = Enum.GetValues<FailureKind>().Select(FailureResults.StatusCode).ToList();

        Assert.Equal(statuses.Count, statuses.Distinct().Count());
    }

    #endregion
}
