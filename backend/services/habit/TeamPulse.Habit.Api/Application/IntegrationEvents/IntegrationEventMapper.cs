using TeamPulse.Habits.Domain.Common;
using TeamPulse.Habits.Domain.Habits.Events;

namespace TeamPulse.Habits.Application.IntegrationEvents;

/// <summary>
/// Turns each domain event into its integration event, one to one (data-model.md section 5,
/// research R3). The mapping is an application decision, so it lives here and not in the outbox.
/// </summary>
public static class IntegrationEventMapper
{
    #region Constants and fields

    /// <summary>The schema version of every Habit event in this slice.</summary>
    public const int SchemaVersion = 1;

    #endregion

    #region Public methods

    /// <summary>The integration event for <paramref name="domainEvent"/>.</summary>
    /// <param name="domainEvent">A Habit domain event.</param>
    /// <returns>The integration event.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The event has no integration event.</exception>
    public static IntegrationEvent Map(IDomainEvent domainEvent) => domainEvent switch
    {
        HabitCreated e => new IntegrationEvent(
            "HabitCreated", SchemaVersion, new HabitCreatedData(e.HabitId, e.OwnerId, e.TeamId, e.ActivityType.Value, e.Visibility.Value)),
        HabitArchived e => new IntegrationEvent(
            "HabitArchived", SchemaVersion, new HabitArchivedData(e.HabitId, e.OwnerId, e.TeamId, e.ActivityType.Value, e.Visibility.Value)),
        HabitCompleted e => new IntegrationEvent(
            "HabitCompleted", SchemaVersion, new HabitCompletedData(e.HabitId, e.OwnerId, e.TeamId, e.ActivityType.Value)),
        _ => throw new ArgumentOutOfRangeException(nameof(domainEvent), domainEvent?.GetType().Name, "No integration event for this domain event."),
    };

    #endregion
}
