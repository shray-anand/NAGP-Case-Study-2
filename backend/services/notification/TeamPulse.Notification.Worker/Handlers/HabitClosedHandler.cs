using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>HabitArchived</c> and <c>HabitCompleted</c>: the habit is inactive for good and is never
/// reminded of again (data-model.md sections 1 and 9). No notification (FR-016).
/// </summary>
public sealed class HabitClosedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>The habit records.</summary>
    private readonly HabitRecords _habits;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">The habit records.</param>
    public HabitClosedHandler(HabitRecords habits)
    {
        ArgumentNullException.ThrowIfNull(habits);
        _habits = habits;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } =
        [(EventCatalog.HabitSource, "HabitArchived"), (EventCatalog.HabitSource, "HabitCompleted")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        await _habits.RecordClosedAsync(message.DataAs<HabitClosedData>(), cancellationToken);
        return ProcessingOutcome.Applied;
    }

    #endregion
}
