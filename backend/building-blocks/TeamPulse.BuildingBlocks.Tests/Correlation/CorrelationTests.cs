using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Correlation;

/// <summary>Correlation IDs (data-model.md section 2, research R5).</summary>
public sealed class CorrelationTests
{
    private const string Header = "X-Correlation-ID";

    [Fact]
    public async Task A_valid_inbound_id_is_kept()
    {
        await using var app = await TeamPulseTestHost.StartAsync();

        using var response = await app.GetAsync("/health", headers: (Header, "demo-123.A_b"));

        Assert.Equal("demo-123.A_b", Assert.Single(response.Headers.GetValues(Header)));
    }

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

    [Fact]
    public async Task A_missing_id_is_generated()
    {
        await using var app = await TeamPulseTestHost.StartAsync();

        using var response = await app.GetAsync("/health");

        Assert.Matches("^[0-9a-f]{32}$", Assert.Single(response.Headers.GetValues(Header)));
    }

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

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> CorrelationIds { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Headers.TryGetValues(Header, out var values))
            {
                CorrelationIds.AddRange(values);
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
