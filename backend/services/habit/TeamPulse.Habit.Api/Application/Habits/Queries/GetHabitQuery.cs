namespace TeamPulse.Habits.Application.Habits.Queries;

/// <summary>Read one habit (FR-010).</summary>
/// <param name="HabitId">The habit.</param>
public sealed record GetHabitQuery(Guid HabitId);
