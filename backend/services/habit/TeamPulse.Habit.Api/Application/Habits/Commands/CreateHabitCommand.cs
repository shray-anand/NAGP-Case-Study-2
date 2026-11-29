namespace TeamPulse.Habits.Application.Habits.Commands;

/// <summary>Create a habit: the raw request fields, validated by <see cref="CreateHabitHandler"/> (data-model.md section 8).</summary>
/// <param name="Name">The raw name.</param>
/// <param name="Description">The raw description; empty or null means none.</param>
/// <param name="ActivityType">The raw activity type.</param>
/// <param name="Visibility">The raw visibility; null means private.</param>
public sealed record CreateHabitCommand(string? Name, string? Description, string? ActivityType, string? Visibility);
