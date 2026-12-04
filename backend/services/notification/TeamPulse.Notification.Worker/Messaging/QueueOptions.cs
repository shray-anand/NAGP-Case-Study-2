namespace TeamPulse.Notification.Messaging;

/// <summary>
/// The notification queue and how the worker consumes it: <c>Queue__Url</c>,
/// <c>Queue__DeadLetterUrl</c>, <c>Queue__ServiceUrl</c>, <c>Queue__MaxConcurrency</c>,
/// <c>Queue__WaitTimeSeconds</c> and <c>Queue__VisibilityTimeoutSeconds</c>, plus the region from
/// <c>AWS_REGION</c> (data-model.md section 14, research R3).
/// </summary>
public sealed class QueueOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "Queue";

    /// <summary>The environment variable the region comes from, outside the section.</summary>
    public const string RegionSetting = "AWS_REGION";

    /// <summary>The concurrency when none is set.</summary>
    public const int DefaultMaxConcurrency = 10;

    /// <summary>The fewest messages handled at once.</summary>
    public const int MinMaxConcurrency = 1;

    /// <summary>The most messages handled at once.</summary>
    public const int MaxMaxConcurrency = 50;

    /// <summary>The long-polling wait when none is set, also the most SQS allows.</summary>
    public const int DefaultWaitTimeSeconds = 20;

    /// <summary>The visibility timeout when none is set, the queue's own.</summary>
    public const int DefaultVisibilityTimeoutSeconds = 60;

    /// <summary>The shortest allowed visibility timeout.</summary>
    public const int MinVisibilityTimeoutSeconds = 30;

    /// <summary>The longest allowed visibility timeout.</summary>
    public const int MaxVisibilityTimeoutSeconds = 600;

    #endregion

    #region Properties

    /// <summary>The notification queue's URL. Required.</summary>
    public string? Url { get; set; }

    /// <summary>The notification dead-letter queue's URL, for never-retry failures. Required.</summary>
    public string? DeadLetterUrl { get; set; }

    /// <summary>An endpoint that replaces SQS (ElasticMQ), or null in AWS.</summary>
    public string? ServiceUrl { get; set; }

    /// <summary>The AWS region, from <c>AWS_REGION</c>. Required when <see cref="ServiceUrl"/> is unset.</summary>
    public string? Region { get; set; }

    /// <summary>How many messages are handled at once, 1 to 50.</summary>
    public int MaxConcurrency { get; set; } = DefaultMaxConcurrency;

    /// <summary>How long one receive waits for messages, 0 to 20 seconds.</summary>
    public int WaitTimeSeconds { get; set; } = DefaultWaitTimeSeconds;

    /// <summary>The visibility a receive and each heartbeat give a message, 30 to 600 seconds.</summary>
    public int VisibilityTimeoutSeconds { get; set; } = DefaultVisibilityTimeoutSeconds;

    /// <summary>Whether a local endpoint replaces SQS, so placeholder credentials are used.</summary>
    public bool UsesLocalEndpoint => !string.IsNullOrWhiteSpace(ServiceUrl);

    /// <summary>
    /// Replaces <see cref="VisibilityTimeoutSeconds"/> without its bounds, so tests can watch the
    /// heartbeat in seconds rather than minutes. Not bound from configuration.
    /// </summary>
    internal TimeSpan? VisibilityOverride { get; set; }

    /// <summary>The visibility in effect.</summary>
    internal TimeSpan Visibility => VisibilityOverride ?? TimeSpan.FromSeconds(VisibilityTimeoutSeconds);

    /// <summary>How often the heartbeat extends a running message's visibility: a third of <see cref="Visibility"/>.</summary>
    internal TimeSpan HeartbeatInterval => Visibility / 3;

    #endregion
}
