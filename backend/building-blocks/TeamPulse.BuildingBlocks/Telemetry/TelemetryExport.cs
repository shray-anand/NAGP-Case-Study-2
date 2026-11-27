namespace TeamPulse.BuildingBlocks.Telemetry;

/// <summary>Whether this process exports telemetry over OTLP.</summary>
/// <param name="Enabled">True when <c>OTEL_EXPORTER_OTLP_ENDPOINT</c> is set.</param>
public sealed record TelemetryExport(bool Enabled);
