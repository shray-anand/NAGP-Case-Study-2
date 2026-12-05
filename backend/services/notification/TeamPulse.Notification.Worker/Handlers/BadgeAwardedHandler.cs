using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>BadgeAwarded</c>: one <c>badge-awarded</c> to the member, once per member and badge however
/// often the award is published (FR-015, research R7). The entry carries the badge's slug only,
/// never its display text.
/// </summary>
public sealed class BadgeAwardedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>Delivers each notification once.</summary>
    private readonly NotificationDeliverer _deliverer;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="deliverer">Delivers each notification once.</param>
    public BadgeAwardedHandler(NotificationDeliverer deliverer)
    {
        ArgumentNullException.ThrowIfNull(deliverer);
        _deliverer = deliverer;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.ChallengeSource, "BadgeAwarded")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var data = message.DataAs<BadgeAwardedData>();
        var entry = NotificationEntry.BadgeAwarded(message, data.UserId, data.BadgeId);
        return await _deliverer.DeliverAsync(entry, cancellationToken) == DeliveryResult.Delivered
            ? ProcessingOutcome.Applied
            : ProcessingOutcome.Duplicate;
    }

    #endregion
}
