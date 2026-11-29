namespace TeamPulse.Habits.Application.IntegrationEvents;

/// <summary>
/// The <c>data</c> of <c>HabitCompleted</c>, schema version 1 (<c>contracts/events/habit-completed.schema.json</c>,
/// data-model.md section 5). No date: consumers use the envelope's <c>occurredAt</c>.
/// </summary>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">The habit's owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The activity type.</param>
public sealed record HabitCompletedData(Guid HabitId, Guid UserId, Guid TeamId, string ActivityType);
