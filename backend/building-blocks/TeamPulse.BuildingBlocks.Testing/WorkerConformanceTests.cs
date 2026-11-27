using System.Net;
using Microsoft.Extensions.DependencyInjection;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// The platform behaviour every service shares, including Notification, which has no public API:
/// an anonymous <c>/health</c> and an <c>X-Correlation-ID</c> on every response.
/// </summary>
/// <typeparam name="TProgram">The service's entry point, which the factory hosts.</typeparam>
/// <param name="factory">The in-memory host of the service under test, shared by the test class.</param>
public abstract class WorkerConformanceTests<TProgram>(TeamPulseFactory<TProgram> factory)
    where TProgram : class
{
    #region Properties

    /// <summary>The in-memory host of the service under test.</summary>
    protected TeamPulseFactory<TProgram> Factory { get; } = factory;

    /// <summary>The service's name and path prefix, as it registered them with the platform defaults.</summary>
    protected TeamPulseServiceDescriptor Descriptor =>
        Factory.Services.GetRequiredService<TeamPulseServiceDescriptor>();

    /// <summary>The current test's cancellation token, which xUnit cancels when the test is aborted.</summary>
    protected static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    #endregion

    #region Tests

    /// <summary><c>/health</c> answers 200 to an anonymous caller, so orchestrators can probe it without a token (FR-019).</summary>
    [Fact]
    public async Task Health_returns_200_without_a_token()
    {
        using var client = Factory.CreateClient();
        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative), Cancellation);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>Every response, including a 404, carries exactly one <c>X-Correlation-ID</c> header (FR-016).</summary>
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

    #endregion

    #region Protected methods

    /// <summary>Paths whose responses are checked for the correlation header.</summary>
    /// <returns>The relative paths to request; subclasses add their own.</returns>
    protected virtual IEnumerable<string> ResponsePaths() => ["/health", "/does-not-exist"];

    #endregion
}
