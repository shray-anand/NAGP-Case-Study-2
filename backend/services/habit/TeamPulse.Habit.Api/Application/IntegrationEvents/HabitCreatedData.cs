namespace TeamPulse.Habits.Application.IntegrationEvents;

/// <summary>
/// The <c>data</c> of <c>HabitCreated</c>, schema version 1 (<c>contracts/events/habit-created.schema.json</c>,
/// data-model.md section 5). Identifiers and categorical fields only: never the name or description
/// (FR-025). Owned by the Habit service (D17).
/// </summary>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">The habit's owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Visibility">The visibility at creation.</param>
public sealed record HabitCreatedData(Guid HabitId, Guid UserId, Guid TeamId, string ActivityType, string Visibility);
