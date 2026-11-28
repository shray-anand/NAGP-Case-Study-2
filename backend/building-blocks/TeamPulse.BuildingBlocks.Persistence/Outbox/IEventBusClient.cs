namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// The one-method port to the event bus (research R5). Production wraps EventBridge's
/// <c>PutEvents</c>; tests swap in a recording fake that can be made to fail.
/// </summary>
public interface IEventBusClient
{
    #region Public methods

    /// <summary>Sends up to 10 entries in one call.</summary>
    /// <param name="entries">The entries, 1 to 10.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>One result per entry, in the same order.</returns>
    /// <exception cref="Exception">The call as a whole failed (bus down, timeout): every entry is unpublished.</exception>
    Task<IReadOnlyList<BusEntryResult>> PutEventsAsync(IReadOnlyList<BusEntry> entries, CancellationToken cancellationToken);

    #endregion
}
