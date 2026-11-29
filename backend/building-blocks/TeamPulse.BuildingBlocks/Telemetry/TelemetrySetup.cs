using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace TeamPulse.BuildingBlocks.Telemetry;

/// <summary>
/// OpenTelemetry tracing and log export (research R11). Export is on only when
/// <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set; an unreachable collector never fails a request
/// (FR-018), because exporters run in the background.
/// </summary>
internal static class TelemetrySetup
{
    #region Constants and fields

    /// <summary>The standard OTLP setting whose presence turns export on.</summary>
    public const string EndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    #endregion

    #region Public methods

    /// <summary>
    /// Registers tracing of incoming requests (except <c>/health</c>), outgoing HTTP calls and the
    /// platform's own activity sources, and log export with scopes, exporting both only when an
    /// endpoint is configured.
    /// </summary>
    /// <param name="builder">The application builder.</param>
    /// <param name="service">The service, whose name becomes <c>service.name</c>.</param>
    public static void AddTeamPulseTelemetry(WebApplicationBuilder builder, TeamPulseServiceDescriptor service)
    {
        var exportEnabled = !string.IsNullOrWhiteSpace(builder.Configuration[EndpointSetting]);
        builder.Services.AddSingleton(new TelemetryExport(exportEnabled));

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(service.Name))
            .WithTracing(tracing =>
            {
                tracing
                    .AddAspNetCoreInstrumentation(options =>
                        options.Filter = context => !context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                    .AddHttpClientInstrumentation()
                    .AddSource(TeamPulseActivitySources.Outbox);
                if (exportEnabled)
                {
                    tracing.AddOtlpExporter();
                }
            })
            .WithLogging(
                logging =>
                {
                    if (exportEnabled)
                    {
                        logging.AddOtlpExporter();
                    }
                },
                options =>
                {
                    // Scopes become log attributes, so correlationId is queryable in Loki.
                    options.IncludeScopes = true;
                    options.IncludeFormattedMessage = true;
                });
    }

    #endregion
}
