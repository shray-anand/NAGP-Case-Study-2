namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// The publisher's timing (<c>Outbox__*</c>, specs/003-habits-activity-logging data-model.md section
/// 7, research R4). The defaults meet SC-004 and SC-005; tests shorten both.
/// </summary>
public sealed class OutboxOptions
{
    #region Constants and fields

    /// <summary>The configuration section.</summary>
    public const string SectionName = "Outbox";

    /// <summary>The poll interval when <c>Outbox__PollIntervalMs</c> isn't set.</summary>
    public const int DefaultPollIntervalMs = 2000;

    /// <summary>The backoff cap when <c>Outbox__MaxBackoffMs</c> isn't set.</summary>
    public const int DefaultMaxBackoffMs = 30000;

    #endregion

    #region Properties

    /// <summary>How often the publisher looks for due rows when no commit signals it, 100 to 60000 ms.</summary>
    public int PollIntervalMs { get; set; } = DefaultPollIntervalMs;

    /// <summary>The longest wait before a failed row is retried, 1000 to 300000 ms.</summary>
    public int MaxBackoffMs { get; set; } = DefaultMaxBackoffMs;

    /// <summary><see cref="PollIntervalMs"/> as a time span.</summary>
    public TimeSpan PollInterval => TimeSpan.FromMilliseconds(PollIntervalMs);

    /// <summary><see cref="MaxBackoffMs"/> as a time span.</summary>
    public TimeSpan MaxBackoff => TimeSpan.FromMilliseconds(MaxBackoffMs);

    #endregion
}
