namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// Where the outbox publishes (<c>Events__*</c> and <c>AWS_REGION</c>,
/// specs/003-habits-activity-logging data-model.md section 7, research R5). Locally
/// <see cref="ServiceUrl"/> points at the event-dispatcher; in AWS it is unset and the SDK's default
/// region and credential chain apply.
/// </summary>
public sealed class EventsOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "Events";

    /// <summary>The environment variable the region comes from, outside the section.</summary>
    public const string RegionSetting = "AWS_REGION";

    /// <summary>The bus used when <c>Events__BusName</c> isn't set.</summary>
    public const string DefaultBusName = "teampulse";

    #endregion

    #region Properties

    /// <summary>The EventBridge bus name.</summary>
    public string BusName { get; set; } = DefaultBusName;

    /// <summary>An absolute <c>http(s)</c> endpoint that replaces EventBridge, or null in AWS.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>The AWS region, from <c>AWS_REGION</c>. Required when <see cref="ServiceUrl"/> is unset.</summary>
    public string? Region { get; set; }

    /// <summary>Whether a local endpoint replaces EventBridge, so anonymous credentials are used.</summary>
    public bool UsesLocalEndpoint => !string.IsNullOrWhiteSpace(ServiceUrl);

    #endregion
}
