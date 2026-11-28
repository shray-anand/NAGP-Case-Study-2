namespace TeamPulse.Habits.Application.Habits.Commands;

/// <summary>Complete or archive a habit (FR-005, FR-006).</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="Status">The raw target status: completed or archived.</param>
public sealed record SetHabitStatusCommand(Guid HabitId, string? Status);
