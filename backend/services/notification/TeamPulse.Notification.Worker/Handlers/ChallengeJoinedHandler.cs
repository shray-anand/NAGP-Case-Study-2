using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>ChallengeJoined</c>: records the member as a participant of the challenge for their team, then
/// delivers one <c>challenge-joined</c> confirmation, once per member and challenge (FR-017,
/// data-model.md sections 3 and 8). The participant is recorded first, so a retry after a sink
/// failure never misses it.
/// </summary>
public sealed class ChallengeJoinedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>The participants.</summary>
    private readonly Participants _participants;

    /// <summary>Delivers each notification once.</summary>
    private readonly NotificationDeliverer _deliverer;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="participants">The participants.</param>
    /// <param name="deliverer">Delivers each notification once.</param>
    public ChallengeJoinedHandler(Participants participants, NotificationDeliverer deliverer)
    {
        ArgumentNullException.ThrowIfNull(participants);
        ArgumentNullException.ThrowIfNull(deliverer);
        _participants = participants;
        _deliverer = deliverer;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.ChallengeSource, "ChallengeJoined")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var data = message.DataAs<ChallengeJoinedData>();
        await _participants.RecordAsync(data, cancellationToken);
        return await _deliverer.DeliverAsync(NotificationEntry.ChallengeJoined(message, data), cancellationToken) == DeliveryResult.Delivered
            ? ProcessingOutcome.Applied
            : ProcessingOutcome.Duplicate;
    }

    #endregion
}
