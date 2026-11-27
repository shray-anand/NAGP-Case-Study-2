using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// A minimal in-memory host built with the TeamPulse defaults. BuildingBlocks tests use it, and so
/// do service tests that need a second, independent service, such as the cross-service token check.
/// </summary>
public sealed class TeamPulseTestHost : IAsyncDisposable
{
    #region Constants and fields

    /// <summary>The default path prefix of the host's API group.</summary>
    public const string Prefix = "/api/test";

    #endregion

    #region Constructors

    /// <summary>Wraps a started application with a test client.</summary>
    private TeamPulseTestHost(WebApplication app, CapturingLoggerProvider logs)
    {
        App = app;
        Logs = logs;
        Client = app.GetTestClient();
    }

    #endregion

    #region Properties

    /// <summary>The running application, for tests that need its services.</summary>
    public WebApplication App { get; }

    /// <summary>A client that sends requests straight to the in-memory server.</summary>
    public HttpClient Client { get; }

    /// <summary>Every log call the host made.</summary>
    public CapturingLoggerProvider Logs { get; }

    #endregion

    #region Public methods

    /// <summary>
    /// Builds and starts a host for a service with the <c>/api/test</c> prefix. Settings default to
    /// the <see cref="TestTokens"/> Auth settings; <paramref name="settings"/> replaces them.
    /// </summary>
    /// <param name="mapApi">Maps the test endpoints onto the service's API group, if any.</param>
    /// <param name="settings">The configuration, in place of the <see cref="TestTokens"/> Auth settings.</param>
    /// <param name="configure">Adjusts the builder after the TeamPulse defaults are added.</param>
    /// <param name="prefix">The API path prefix; <c>null</c> for a worker with no public API.</param>
    /// <returns>The started host, which the caller disposes.</returns>
    public static async Task<TeamPulseTestHost> StartAsync(
        Action<RouteGroupBuilder>? mapApi = null,
        IReadOnlyDictionary<string, string?>? settings = null,
        Action<WebApplicationBuilder>? configure = null,
        string? prefix = Prefix)
    {
        var app = Build(settings, configure, prefix, out var logs);
        if (mapApi is not null)
        {
            mapApi(app.MapTeamPulseApi());
        }

        await app.StartAsync(TestContext.Current.CancellationToken);
        return new TeamPulseTestHost(app, logs);
    }

    /// <summary>Builds a host without starting it, for startup-failure tests.</summary>
    /// <param name="settings">The configuration; <c>null</c> for the <see cref="TestTokens"/> Auth settings.</param>
    /// <param name="configure">Adjusts the builder after the TeamPulse defaults are added.</param>
    /// <param name="prefix">The API path prefix; <c>null</c> for a worker with no public API.</param>
    /// <param name="logs">Receives the provider that captures the host's logs.</param>
    /// <returns>The built, unstarted application.</returns>
    public static WebApplication Build(
        IReadOnlyDictionary<string, string?>? settings,
        Action<WebApplicationBuilder>? configure,
        string? prefix,
        out CapturingLoggerProvider logs)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        // Added first, like environment variables in a container: the defaults read some settings
        // (such as OTEL_EXPORTER_OTLP_ENDPOINT) while registering services.
        builder.Configuration.AddInMemoryCollection(settings ?? TestTokens.Instance.AuthSettings);
        builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor("test", prefix));

        logs = new CapturingLoggerProvider();
        builder.Logging.AddProvider(logs);
        configure?.Invoke(builder);

        var app = builder.Build();
        app.UseTeamPulseDefaults();
        return app;
    }

    /// <summary>Sends a GET, optionally with a bearer token and extra headers.</summary>
    /// <param name="path">The relative path, including the prefix.</param>
    /// <param name="token">The bearer token; <c>null</c> for an anonymous request.</param>
    /// <param name="headers">Extra headers, added without validation so malformed values can be tested.</param>
    /// <returns>The response, which the caller disposes.</returns>
    public async Task<HttpResponseMessage> GetAsync(string path, string? token = null, params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Asserts a 200, naming the logged rejection reason if the request was refused.</summary>
    /// <param name="response">The response to check.</param>
    public void AssertAccepted(HttpResponseMessage response)
    {
        var reasons = string.Join(", ", Logs.WithEvent("auth_failed").Select(e => e["reason"]));
        Assert.True(
            response.StatusCode == System.Net.HttpStatusCode.OK,
            $"Expected 200 but got {(int)response.StatusCode}; auth_failed reasons: [{reasons}]");
    }

    /// <summary>Stops the application and disposes the client and the log provider.</summary>
    /// <returns>A task that completes when the host has stopped.</returns>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.DisposeAsync();
        Logs.Dispose();
    }

    #endregion
}
