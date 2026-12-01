namespace TeamPulse.Tracking.Infrastructure.Streaks;

/// <summary>
/// Where the streak store is and how long to wait for it (<c>Streaks__*</c> and <c>AWS_REGION</c>,
/// specs/004-event-pipeline-streaks data-model.md section 10, research R8 and R9). Locally
/// <see cref="ServiceUrl"/> points at DynamoDB Local; in AWS it is unset and the task role reads the
/// table in the region.
/// </summary>
public sealed class StreaksOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "Streaks";

    /// <summary>The environment variable the region comes from, outside the section.</summary>
    public const string RegionSetting = "AWS_REGION";

    /// <summary>The table when <c>Streaks__TableName</c> isn't set.</summary>
    public const string DefaultTableName = "tracking-streaks";

    /// <summary>The timeout when <c>Streaks__TimeoutMs</c> isn't set.</summary>
    public const int DefaultTimeoutMs = 2000;

    #endregion

    #region Properties

    /// <summary>The DynamoDB table <c>streak-processor</c> writes.</summary>
    public string TableName { get; set; } = DefaultTableName;

    /// <summary>An absolute <c>http(s)</c> endpoint that replaces DynamoDB (DynamoDB Local), or null in AWS.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>How long one read may take, 200 to 10000 ms, before the read answers <c>503</c>.</summary>
    public int TimeoutMs { get; set; } = DefaultTimeoutMs;

    /// <summary>The AWS region, from <c>AWS_REGION</c>. Required when <see cref="ServiceUrl"/> is unset.</summary>
    public string? Region { get; set; }

    /// <summary><see cref="TimeoutMs"/> as a time span.</summary>
    public TimeSpan Timeout => TimeSpan.FromMilliseconds(TimeoutMs);

    /// <summary>Whether a local endpoint replaces DynamoDB, so placeholder credentials are used.</summary>
    public bool UsesLocalEndpoint => !string.IsNullOrWhiteSpace(ServiceUrl);

    #endregion
}
