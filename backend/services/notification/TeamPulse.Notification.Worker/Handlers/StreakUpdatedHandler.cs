using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;
using TeamPulse.Notification.Rules;
using TeamPulse.Notification.Store;

namespace TeamPulse.Notification.Handlers;

/// <summary>
/// <c>StreakUpdated</c>: when the streak reaches a milestone not announced yet for the habit, one
/// <c>streak-milestone</c> to its owner (FR-014, research R8). A jump announces only the highest
/// milestone reached. Below the first milestone nothing is read or written.
/// </summary>
public sealed class StreakUpdatedHandler : IEventHandler
{
    #region Constants and fields

    /// <summary>The habit records, for the activity type.</summary>
    private readonly HabitRecords _habits;

    /// <summary>Announces each milestone once.</summary>
    private readonly NotificationDeliverer _deliverer;

    #endregion

    #region Constructors

    /// <summary>Creates the handler.</summary>
    /// <param name="habits">The habit records.</param>
    /// <param name="deliverer">Announces each milestone once.</param>
    public StreakUpdatedHandler(HabitRecords habits, NotificationDeliverer deliverer)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(deliverer);
        _habits = habits;
        _deliverer = deliverer;
    }

    #endregion

    #region Properties

    /// <inheritdoc />
    public IReadOnlyList<(string Source, string DetailType)> Handles { get; } = [(EventCatalog.TrackingSource, "StreakUpdated")];

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task<ProcessingOutcome> HandleAsync(EventMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var data = message.DataAs<StreakUpdatedData>();
        if (Milestones.ForStreak(data.CurrentStreak) is not { } milestone)
        {
            return ProcessingOutcome.Unchanged;
        }

        var activityType = await _habits.ActivityTypeOfAsync(data.UserId, data.HabitId, cancellationToken);
        var entry = NotificationEntry.StreakMilestone(message, data.UserId, data.HabitId, milestone, activityType);
        var result = await _deliverer.DeliverMilestoneAsync(
            MilestoneRecords.StreakKey(data.HabitId), milestone, _ => Task.FromResult<IReadOnlyList<NotificationEntry>>([entry]), cancellationToken);
        return result == DeliveryResult.Delivered ? ProcessingOutcome.Applied : ProcessingOutcome.Duplicate;
    }

    #endregion
}
