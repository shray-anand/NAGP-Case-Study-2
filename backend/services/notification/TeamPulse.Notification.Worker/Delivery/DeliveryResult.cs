namespace TeamPulse.Notification.Delivery;

/// <summary>What delivering one exact notification did (research R7).</summary>
public enum DeliveryResult
{
    /// <summary>The entry was written by this copy.</summary>
    Delivered,

    /// <summary>The entry had been delivered before; nothing was written.</summary>
    AlreadyDelivered,
}
