namespace TeamPulse.Habits.Application.IntegrationEvents;

/// <summary>
/// The <c>data</c> of <c>HabitArchived</c>, schema version 1 (<c>contracts/events/habit-archived.schema.json</c>,
/// data-model.md section 5). No dates: consumers use the envelope's <c>occurredAt</c>.
/// </summary>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">The habit's owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Visibility">The visibility at the time of the event.</param>
public sealed record HabitArchivedData(Guid HabitId, Guid UserId, Guid TeamId, string ActivityType, string Visibility);
