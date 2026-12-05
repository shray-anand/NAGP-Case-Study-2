using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Handles the events of one or more accepted <c>(source, detail-type)</c> pairs (data-model.md
/// section 9). A handler is idempotent: running it again for the same event changes nothing more
/// (FR-009). It throws <see cref="RetryableFailure"/>, <c>SinkFailedException</c> or
/// <c>DynamoStoreUnavailableException</c> when a retry may succeed.
/// </summary>
public interface IEventHandler
{
    #region Properties

    /// <summary>The pairs this handler handles.</summary>
    IReadOnlyList<(string Source, string DetailType)> Handles { get; }

    #endregion

    #region Public methods

    /// <summary>Handles one checked event.</summary>
    /// <param name="message">The event, with its <c>data</c> already read.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>What handling did.</returns>
    Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken);

    #endregion
}
