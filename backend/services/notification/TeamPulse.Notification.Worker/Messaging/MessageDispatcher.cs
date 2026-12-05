using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Reads a queue message (research R4) and routes the checked event to the handler registered for
/// its <c>source</c> and <c>detail-type</c>. An accepted pair with no registered handler is a
/// never-retry failure: retrying can't make a handler appear.
/// </summary>
public sealed class MessageDispatcher
{
    #region Constants and fields

    /// <summary>The problem for an event nobody handles.</summary>
    public const string NoHandlerProblem = "event: no handler is registered for this source and detail-type";

    /// <summary>The handlers by pair.</summary>
    private readonly Dictionary<(string Source, string DetailType), IEventHandler> _handlers = [];

    #endregion

    #region Constructors

    /// <summary>Creates the dispatcher.</summary>
    /// <param name="handlers">The registered handlers.</param>
    /// <exception cref="InvalidOperationException">Two handlers claim the same pair, or a handler claims a pair the catalog doesn't accept.</exception>
    public MessageDispatcher(IEnumerable<IEventHandler> handlers)
    {
        ArgumentNullException.ThrowIfNull(handlers);
        foreach (var handler in handlers)
        {
            foreach (var pair in handler.Handles)
            {
                if (!EventCatalog.Accepted.Contains(pair))
                {
                    throw new InvalidOperationException($"{handler.GetType().Name} handles {pair.DetailType}, which the event catalog doesn't accept.");
                }

                if (!_handlers.TryAdd(pair, handler))
                {
                    throw new InvalidOperationException($"Two handlers are registered for {pair.Source} {pair.DetailType}.");
                }
            }
        }
    }

    #endregion

    #region Public methods

    /// <summary>Checks a message body: the EventBridge shape, the envelope, the data, and that a handler exists.</summary>
    /// <param name="body">The message body.</param>
    /// <returns>The event, or the problem that makes the message a never-retry failure.</returns>
    public ReadResult Read(string body)
    {
        var result = EventEnvelopeReader.Read(body);
        return result.Message is { } message && !_handlers.ContainsKey((message.Source, message.DetailType))
            ? ReadResult.Rejected(NoHandlerProblem, message.DetailType, message.CorrelationId)
            : result;
    }

    /// <summary>Runs the handler for a checked event.</summary>
    /// <param name="message">An event <see cref="Read"/> accepted.</param>
    /// <param name="cancellationToken">The caller's token.</param>
    /// <returns>What handling did.</returns>
    public Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        return _handlers[(message.Source, message.DetailType)].HandleAsync(message, cancellationToken);
    }

    #endregion
}
