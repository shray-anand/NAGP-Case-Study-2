namespace TeamPulse.Notification.Delivery;

/// <summary>
/// Where notification entries are written (research R9, D27): a dedicated OTLP stream locally,
/// the <c>/teampulse/notifications</c> log group in AWS, chosen by <c>NotificationLog__Target</c>.
/// "Written" means accepted by that pipeline, which the claim protocol relies on (research R7).
/// </summary>
public interface INotificationSink
{
    #region Public methods

    /// <summary>Writes one entry, setting its <c>deliveredAt</c>.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when the entry is written.</returns>
    /// <exception cref="SinkFailedException">The entry couldn't be written.</exception>
    Task WriteAsync(NotificationEntry entry, CancellationToken cancellationToken);

    #endregion
}
