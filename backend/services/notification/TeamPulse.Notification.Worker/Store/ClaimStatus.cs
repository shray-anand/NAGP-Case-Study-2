namespace TeamPulse.Notification.Store;

/// <summary>What a delivery claim attempt found (data-model.md section 4, research R7).</summary>
public enum ClaimStatus
{
    /// <summary>This copy holds the claim and writes the entry.</summary>
    Claimed,

    /// <summary>The notification was delivered before: nothing to write (outcome <c>duplicate</c>).</summary>
    AlreadyDelivered,

    /// <summary>Another copy holds a live claim: retry later (<c>claim_held</c>).</summary>
    Held,
}
