namespace TeamPulse.Notification.Delivery;

/// <summary>
/// Where notification entries go: <c>NotificationLog__Target</c>, <c>NotificationLog__LogGroupName</c>
/// and <c>NotificationLog__FlushTimeoutMs</c> (data-model.md section 14, research R9), plus the OTLP
/// endpoint the <c>otlp</c> target needs, from <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>.
/// </summary>
public sealed class NotificationLogOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "NotificationLog";

    /// <summary>A dedicated OTLP stream, the Loki label <c>teampulse_log_stream</c> (local).</summary>
    public const string OtlpTarget = "otlp";

    /// <summary><c>PutLogEvents</c> to a dedicated log group (AWS).</summary>
    public const string CloudWatchTarget = "cloudwatch";

    /// <summary>The setting the OTLP endpoint comes from, outside the section.</summary>
    public const string OtlpEndpointSetting = "OTEL_EXPORTER_OTLP_ENDPOINT";

    /// <summary>The flush timeout when none is set.</summary>
    public const int DefaultFlushTimeoutMs = 5000;

    /// <summary>The shortest allowed flush timeout.</summary>
    public const int MinFlushTimeoutMs = 500;

    /// <summary>The longest allowed flush timeout.</summary>
    public const int MaxFlushTimeoutMs = 30000;

    #endregion

    #region Properties

    /// <summary><see cref="OtlpTarget"/> or <see cref="CloudWatchTarget"/>. Required.</summary>
    public string? Target { get; set; }

    /// <summary>The log group, for example <c>/teampulse/notifications</c>. Required with <see cref="CloudWatchTarget"/>.</summary>
    public string? LogGroupName { get; set; }

    /// <summary>How long writing one entry may take, 500 to 30000 ms.</summary>
    public int FlushTimeoutMs { get; set; } = DefaultFlushTimeoutMs;

    /// <summary>The OTLP endpoint, from <c>OTEL_EXPORTER_OTLP_ENDPOINT</c>. Required with <see cref="OtlpTarget"/>.</summary>
    public string? OtlpEndpoint { get; set; }

    #endregion
}
