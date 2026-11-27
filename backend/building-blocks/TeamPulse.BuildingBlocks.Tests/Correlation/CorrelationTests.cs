using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Correlation;

/// <summary>Correlation IDs (data-model.md section 2, research R5).</summary>
public sealed class CorrelationTests
{
    #region Constants and fields

    /// <summary>The header that carries the correlation ID in and out.</summary>
    private const string Header = "X-Correlation-ID";

    #endregion

    #region Tests

    /// <summary>An inbound ID made of allowed characters is echoed back unchanged.</summary>
    [Fact]
    public async Task A_valid_inbound_id_is_kept()
    {
        await using var app = await TeamPulseTestHost.StartAsync();

        using var response = await app.GetAsync("/health", headers: (Header, "demo-123.A_b"));

        Assert.Equal("demo-123.A_b", Assert.Single(response.Headers.GetValues(Header)));
    }

    /// <summary>An inbound ID that is empty or has disallowed characters is replaced by a generated 32-hex-digit ID.</summary>
    [Theory]
    [InlineData("bad id!")]
    [InlineData("")]
    [InlineData("contains/slash")]
    public async Task A_malformed_inbound_id_is_replaced(string inbound)
    {
        await using var app = await TeamPulseTestHost.StartAsync();

        using var response = await app.GetAsync("/health", headers: (Header, inbound));

        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues(Header)));
    }

    /// <summary>The 64-character length limit is inclusive: 64 characters are kept and 65 are replaced.</summary>
    [Fact]
    public async Task A_65_character_id_is_replaced_and_64_is_kept()
    {
        await using var app = await TeamPulseTestHost.StartAsync();
        var max = new string('a', 64);

        using var kept = await app.GetAsync("/health", headers: (Header, max));
        using var replaced = await app.GetAsync("/health", headers: (Header, max + "a"));

        Assert.Equal(max, Assert.Single(kept.Headers.GetValues(Header)));
        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(replaced.Headers.GetValues(Header)));
    }

    /// <summary>A request without the header gets a generated 32-hex-digit ID on its response.</summary>
    [Fact]
    public async Task A_missing_id_is_generated()
    {
        await using var app = await TeamPulseTestHost.StartAsync();

        using var response = await app.GetAsync("/health");

        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues(Header)));
    }

    /// <summary>A downstream call made through <c>IHttpClientFactory</c> during a request carries that request's correlation ID.</summary>
    [Fact]
    public async Task An_outgoing_call_from_IHttpClientFactory_forwards_the_id()
    {
        var downstream = new RecordingHandler();
        await using var app = await TeamPulseTestHost.StartAsync(
            api => api.MapGet("/outgoing", async (IHttpClientFactory clients) =>
            {
                using var client = clients.CreateClient("downstream");
                using var _ = await client.GetAsync(new Uri("http://downstream.test/ping"));
                return Results.Ok();
            }).AllowAnonymous(),
            configure: builder => builder.Services
                .AddHttpClient("downstream")
                .ConfigurePrimaryHttpMessageHandler(() => downstream));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/outgoing", headers: (Header, "trace-me-42"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["trace-me-42"], downstream.CorrelationIds);
    }

    #endregion

    #region Nested types

    /// <summary>A stand-in downstream service that records the correlation IDs it receives and answers 200.</summary>
    private sealed class RecordingHandler : HttpMessageHandler
    {
        /// <summary>The correlation header values of every request received, in order.</summary>
        public List<string> CorrelationIds { get; } = [];

        /// <summary>Records the request's correlation header and answers 200 without any network call.</summary>
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.TryGetValues(Header, out var values))
            {
                CorrelationIds.AddRange(values);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    #endregion
}
