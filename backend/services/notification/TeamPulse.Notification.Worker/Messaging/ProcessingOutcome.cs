namespace TeamPulse.Notification.Messaging;

/// <summary>What handling one event did: <c>event_processed.outcome</c>, logged lower-case (data-model.md section 13).</summary>
public enum ProcessingOutcome
{
    /// <summary>The store changed or a notification was delivered.</summary>
    Applied,

    /// <summary>Nothing needed doing (no milestone reached, nobody to remind, a group too small).</summary>
    Unchanged,

    /// <summary>Everything this event causes had been done before (redelivery).</summary>
    Duplicate,

    /// <summary>The event is too old to act on (a reminder run more than 7 days old).</summary>
    Stale,
}
