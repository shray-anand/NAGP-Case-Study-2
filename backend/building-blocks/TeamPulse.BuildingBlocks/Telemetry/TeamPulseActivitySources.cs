namespace TeamPulse.BuildingBlocks.Telemetry;

/// <summary>
/// The names of the platform's own activity sources. <see cref="TelemetrySetup"/> registers each
/// one with the tracer, so its spans are exported with the service's.
/// </summary>
public static class TeamPulseActivitySources
{
    #region Constants and fields

    /// <summary>The outbox publisher's <c>outbox publish</c> spans (specs/003-habits-activity-logging research R16).</summary>
    public const string Outbox = "TeamPulse.Outbox";

    #endregion
}
