namespace TeamPulse.BuildingBlocks;

/// <summary>
/// Identifies a TeamPulse service. Both values are code constants, never configuration
/// (data-model.md section 9).
/// </summary>
/// <param name="Name">The service name written to every log entry and used as the OpenTelemetry
/// <c>service.name</c>, for example <c>identity</c>.</param>
/// <param name="PathPrefix">The public API prefix, for example <c>/api/identity</c>, or
/// <c>null</c> for a service with no public API (Notification).</param>
public sealed record TeamPulseServiceDescriptor(string Name, string? PathPrefix)
{
    #region Properties

    /// <summary>True when the service exposes a public API behind the gateway.</summary>
    public bool HasPublicApi => PathPrefix is not null;

    #endregion
}
