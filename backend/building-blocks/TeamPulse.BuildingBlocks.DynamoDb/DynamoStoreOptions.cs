namespace TeamPulse.BuildingBlocks.DynamoDb;

/// <summary>
/// Where one DynamoDB store is and how long to wait for it: <c>&lt;Section&gt;__TableName</c>,
/// <c>&lt;Section&gt;__ServiceUrl</c>, <c>&lt;Section&gt;__TimeoutMs</c>, and the region from
/// <c>AWS_REGION</c> (D24, specs/005-challenges-leaderboards-badges research R13). Locally
/// <see cref="ServiceUrl"/> points at DynamoDB Local; in AWS it is unset and the task role reads the
/// table in the region. Bound as named options, one name per section (<c>Streaks</c>, <c>Progress</c>).
/// </summary>
public sealed class DynamoStoreOptions
{
    #region Constants and fields

    /// <summary>The environment variable the region comes from, outside the section.</summary>
    public const string RegionSetting = "AWS_REGION";

    /// <summary>The timeout when <c>&lt;Section&gt;__TimeoutMs</c> isn't set.</summary>
    public const int DefaultTimeoutMs = 2000;

    /// <summary>The shortest allowed timeout.</summary>
    public const int MinTimeoutMs = 200;

    /// <summary>The longest allowed timeout.</summary>
    public const int MaxTimeoutMs = 10000;

    #endregion

    #region Properties

    /// <summary>The DynamoDB table. Each registration supplies its default.</summary>
    public string TableName { get; set; } = string.Empty;

    /// <summary>An absolute <c>http(s)</c> endpoint that replaces DynamoDB (DynamoDB Local), or null in AWS.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>How long one read may take, 200 to 10000 ms, before the read counts as a timeout.</summary>
    public int TimeoutMs { get; set; } = DefaultTimeoutMs;

    /// <summary>The AWS region, from <c>AWS_REGION</c>. Required when <see cref="ServiceUrl"/> is unset.</summary>
    public string? Region { get; set; }

    /// <summary><see cref="TimeoutMs"/> as a time span.</summary>
    public TimeSpan Timeout => TimeSpan.FromMilliseconds(TimeoutMs);

    /// <summary>Whether a local endpoint replaces DynamoDB, so placeholder credentials are used.</summary>
    public bool UsesLocalEndpoint => !string.IsNullOrWhiteSpace(ServiceUrl);

    #endregion
}
