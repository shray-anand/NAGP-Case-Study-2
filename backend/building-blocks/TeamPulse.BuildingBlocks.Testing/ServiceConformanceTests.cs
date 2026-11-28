using System.Net;
using System.Text.Json;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// Conformance and contract tests for a service with a public API (research R6). A service test
/// project subclasses this in a few lines.
/// </summary>
/// <typeparam name="TProgram">The service's entry point, which the factory hosts.</typeparam>
/// <param name="factory">The in-memory host of the service under test, shared by the test class.</param>
public abstract class ServiceConformanceTests<TProgram>(TeamPulseFactory<TProgram> factory)
    : WorkerConformanceTests<TProgram>(factory)
    where TProgram : class
{
    #region Properties

    /// <summary>
    /// The contract operations the service doesn't serve yet (their <c>operationId</c>s), left out of
    /// the contract comparison. Each slice's story removes its operations as it adds their
    /// endpoints; the comparison fails if a listed operation is already served. Empty by default.
    /// </summary>
    protected virtual IReadOnlySet<string> PendingOperationIds => new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The service's public path prefix, for example <c>/api/identity</c>; a worker has none and uses <see cref="WorkerConformanceTests{TProgram}"/>.</summary>
    private string Prefix => Descriptor.PathPrefix
        ?? throw new InvalidOperationException($"{Descriptor.Name} has no public API; use WorkerConformanceTests.");

    #endregion

    #region Tests

    /// <summary>An unknown path under the service's prefix answers 404 problem details that carry the response's correlation ID.</summary>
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

    /// <summary>The served OpenAPI document matches the service's contract in <c>contracts/openapi/</c> (FR-020, research R6).</summary>
    [Fact]
    public async Task Api_description_matches_the_contract()
    {
        using var client = Factory.CreateClient();
        var url = $"{Prefix}/openapi/v1.json";
        using var response = await client.GetAsync(new Uri(url, UriKind.Relative), Cancellation);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var served = OpenApiContractComparer.ParseServed(await response.Content.ReadAsStringAsync(Cancellation), url);
        var contract = await OpenApiContractComparer.LoadContractAsync(Descriptor.Name, Cancellation);

        Assert.Empty(OpenApiContractComparer.Compare(contract, served, PendingOperationIds));
    }

    /// <summary>
    /// A service without <c>Auth:PublicKeyPem</c> refuses to start, and logs the missing setting's
    /// name but never a key (FR-021).
    /// </summary>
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

    #endregion

    #region Protected methods

    /// <summary>Adds the prefixed 404 and the OpenAPI document to the paths checked for the correlation header.</summary>
    /// <returns>The base paths plus the service's prefixed paths.</returns>
    protected override IEnumerable<string> ResponsePaths() =>
        [.. base.ResponsePaths(), $"{Prefix}/does-not-exist", $"{Prefix}/openapi/v1.json"];

    #endregion
}
