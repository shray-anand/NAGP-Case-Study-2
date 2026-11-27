using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using OpenTelemetry.Trace;
using TeamPulse.BuildingBlocks.Telemetry;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.BuildingBlocks.Tests.Telemetry;

/// <summary>Telemetry export (research R11, FR-016, FR-018).</summary>
public sealed class TelemetryTests
{
    private static Dictionary<string, string?> SettingsWithEndpoint(string? endpoint)
    {
        var settings = new Dictionary<string, string?>(TestTokens.Instance.AuthSettings);
        if (endpoint is not null)
        {
            settings["OTEL_EXPORTER_OTLP_ENDPOINT"] = endpoint;
        }

        return settings;
    }

    [Fact]
    public async Task Without_an_endpoint_no_exporter_is_registered_and_requests_succeed()
    {
        await using var app = await TeamPulseTestHost.StartAsync(settings: SettingsWithEndpoint(null));

        using var response = await app.GetAsync("/health");

        app.AssertAccepted(response);
        Assert.False(app.App.Services.GetRequiredService<TelemetryExport>().Enabled);
    }

    [Fact]
    public async Task An_unreachable_endpoint_never_fails_a_request()
    {
        // Port 9 (discard) has nothing listening: every export attempt fails.
        await using var app = await TeamPulseTestHost.StartAsync(
            api => api.MapGet("/work", (ILogger<TelemetryTests> logger) =>
            {
                logger.LogInformation("doing work");
                return Results.Ok();
            }),
            settings: SettingsWithEndpoint("http://127.0.0.1:9"));

        Assert.True(app.App.Services.GetRequiredService<TelemetryExport>().Enabled);
        for (var i = 0; i < 5; i++)
        {
            using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/work", TestTokens.Instance.Create());
            app.AssertAccepted(response);
        }
    }

    [Fact]
    public async Task The_request_span_carries_the_correlation_id_tag()
    {
        var spans = new List<Activity>();
        await using var app = await TeamPulseTestHost.StartAsync(
            configure: builder => builder.Services.ConfigureOpenTelemetryTracerProvider(t => t.AddInMemoryExporter(spans)));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/anything", headers: ("X-Correlation-ID", "span-tag-1"));
        app.App.Services.GetRequiredService<TracerProvider>().ForceFlush();

        Assert.Contains(spans, s => s.Kind == ActivityKind.Server && (string?)s.GetTagItem("correlation.id") == "span-tag-1");
    }

    [Fact]
    public async Task The_exported_log_record_has_a_correlationId_attribute()
    {
        var records = new List<LogRecord>();
        await using var app = await TeamPulseTestHost.StartAsync(
            api => api.MapGet("/log", (ILogger<TelemetryTests> logger) =>
            {
                logger.LogInformation("exported entry");
                return Results.Ok();
            }).AllowAnonymous(),
            configure: builder => builder.Services.ConfigureOpenTelemetryLoggerProvider(l => l.AddInMemoryExporter(records)));

        using var response = await app.GetAsync($"{TeamPulseTestHost.Prefix}/log", headers: ("X-Correlation-ID", "otlp-attr-1"));
        app.AssertAccepted(response);

        var record = Assert.Single(records, r => r.FormattedMessage == "exported entry" || r.Body == "exported entry");
        var attributes = new Dictionary<string, object?>();
        record.ForEachScope(
            static (scope, attrs) =>
            {
                foreach (var pair in scope)
                {
                    attrs[pair.Key] = pair.Value;
                }
            },
            attributes);

        Assert.Equal("otlp-attr-1", attributes["correlationId"]);
    }
}
