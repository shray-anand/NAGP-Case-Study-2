using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// The platform behaviour every service shares, including Notification, which has no public API:
/// an anonymous <c>/health</c> and an <c>X-Correlation-ID</c> on every response.
/// </summary>
public abstract class WorkerConformanceTests<TProgram>(TeamPulseFactory<TProgram> factory)
    where TProgram : class
{
    protected TeamPulseFactory<TProgram> Factory { get; } = factory;

    protected TeamPulseServiceDescriptor Descriptor =>
        Factory.Services.GetRequiredService<TeamPulseServiceDescriptor>();

    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Health_returns_200_without_a_token()
    {
        using var client = Factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Every_response_has_exactly_one_correlation_id()
    {
        using var client = Factory.CreateClient();
        foreach (var path in ResponsePaths())
        {
            using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancellation);
            Assert.True(response.Headers.TryGetValues("X-Correlation-ID", out var values), $"{path} has no X-Correlation-ID");
            Assert.Single(values);
        }
    }

    /// <summary>Paths whose responses are checked for the correlation header.</summary>
    protected virtual IEnumerable<string> ResponsePaths() => ["/health", "/does-not-exist"];
}

/// <summary>
/// Conformance and contract tests for a service with a public API (research R6). A service test
/// project subclasses this in a few lines.
/// </summary>
public abstract class ServiceConformanceTests<TProgram>(TeamPulseFactory<TProgram> factory)
    : WorkerConformanceTests<TProgram>(factory)
    where TProgram : class
{
    private string Prefix => Descriptor.PathPrefix
        ?? throw new InvalidOperationException($"{Descriptor.Name} has no public API; use WorkerConformanceTests.");

    [Fact]
    public async Task Unknown_path_under_the_prefix_returns_404_problem_details()
    {
        using var client = Factory.CreateClient();
        using var response = await client.GetAsync(new Uri($"{Prefix}/does-not-exist", UriKind.Relative), Cancellation);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Cancellation));
        Assert.Equal(404, body.RootElement.GetProperty("status").GetInt32());
        Assert.Equal(
            Assert.Single(response.Headers.GetValues("X-Correlation-ID")),
            body.RootElement.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Api_description_matches_the_contract()
    {
        using var client = Factory.CreateClient();
        var url = $"{Prefix}/openapi/v1.json";
        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var served = OpenApiContractComparer.ParseServed(await response.Content.ReadAsStringAsync(Cancellation), url);
        var contract = await OpenApiContractComparer.LoadContractAsync(Descriptor.Name, Cancellation);

        Assert.Empty(OpenApiContractComparer.Compare(contract, served));
    }

    [Fact]
    public void Missing_public_key_fails_startup()
    {
        using var broken = TeamPulseFactory<TProgram>.WithoutSetting("Auth:PublicKeyPem");

        // Touching Services builds and starts the host, which validates the Auth settings.
        Assert.ThrowsAny<Exception>(() => broken.Services);

        // FR-021: the startup failure is logged, naming the setting and never the key itself.
        var logged = string.Join('\n', broken.Logs.Entries.Select(e => e.AllText));
        Assert.Contains("Auth__PublicKeyPem", logged, StringComparison.Ordinal);
        Assert.DoesNotContain("BEGIN PUBLIC KEY", logged, StringComparison.Ordinal);
    }

    protected override IEnumerable<string> ResponsePaths() =>
        [.. base.ResponsePaths(), $"{Prefix}/does-not-exist", $"{Prefix}/openapi/v1.json"];
}
