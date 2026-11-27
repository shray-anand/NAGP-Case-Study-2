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
    public const string Prefix = "/api/test";

    private TeamPulseTestHost(WebApplication app, CapturingLoggerProvider logs)
    {
        App = app;
        Logs = logs;
        Client = app.GetTestClient();
    }

    public WebApplication App { get; }

    public HttpClient Client { get; }

    public CapturingLoggerProvider Logs { get; }

    /// <summary>
    /// Builds and starts a host for a service with the <c>/api/test</c> prefix. Settings default to
    /// the <see cref="TestTokens"/> Auth settings; <paramref name="settings"/> replaces them.
    /// </summary>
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
    public void AssertAccepted(HttpResponseMessage response)
    {
        var reasons = string.Join(", ", Logs.WithEvent("auth_failed").Select(e => e["reason"]));
        Assert.True(
            response.StatusCode == System.Net.HttpStatusCode.OK,
            $"Expected 200 but got {(int)response.StatusCode}; auth_failed reasons: [{reasons}]");
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.DisposeAsync();
        Logs.Dispose();
    }
}
