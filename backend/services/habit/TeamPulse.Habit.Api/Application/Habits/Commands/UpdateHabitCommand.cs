namespace TeamPulse.Habits.Application.Habits.Commands;

/// <summary>Edit a habit: the raw request fields, validated by <see cref="UpdateHabitHandler"/> (data-model.md section 8).</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="Name">The raw name.</param>
/// <param name="Description">The raw description; empty or null clears it.</param>
/// <param name="Visibility">The raw visibility.</param>
/// <param name="ActivityType">The raw activity type, or null; it must equal the stored one.</param>
public sealed record UpdateHabitCommand(Guid HabitId, string? Name, string? Description, string? Visibility, string? ActivityType);
