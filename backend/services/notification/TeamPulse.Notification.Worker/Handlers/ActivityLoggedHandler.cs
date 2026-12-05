using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>ActivityLogged</c>: the habit has an entry, done or missed, for its day, so it isn't reminded
/// of that day (data-model.md sections 2 and 9, FR-012). No notification (FR-016).
/// </summary>
public sealed class ActivityLoggedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>The logged days.</summary>
    private readonly LoggedDays _days;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="days">The logged days.</param>
    public ActivityLoggedHandler(LoggedDays days)
    {
        ArgumentNullException.ThrowIfNull(days);
        _days = days;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.TrackingSource, "ActivityLogged")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await _days.RecordAsync(message.DataAs<ActivityLoggedData>(), cancellationToken);
        return ProcessingOutcome.Applied;
    }

    #endregion
}
