using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>HabitCreated</c>: records the habit for reminders, created on the UTC date of the event's
/// <c>occurredAt</c> (data-model.md sections 1 and 9). No notification.
/// </summary>
public sealed class HabitCreatedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>The habit records.</summary>
    private readonly HabitRecords _habits;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">The habit records.</param>
    public HabitCreatedHandler(HabitRecords habits)
    {
        ArgumentNullException.ThrowIfNull(habits);
        _habits = habits;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.HabitSource, "HabitCreated")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await _habits.RecordCreatedAsync(message.DataAs<HabitCreatedData>(), message.OccurredOn, cancellationToken);
        return ProcessingOutcome.Applied;
    }

    #endregion
}
