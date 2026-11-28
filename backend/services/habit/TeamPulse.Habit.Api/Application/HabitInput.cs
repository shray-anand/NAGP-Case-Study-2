namespace TeamPulse.Habits.Application;

/// <summary>The raw fields of a create or edit request, validated by the handler (data-model.md section 8).</summary>
/// <param name="Name">The raw name.</param>
/// <param name="Description">The raw description; empty or null means none.</param>
/// <param name="ActivityType">The raw activity type: required on create, optional and unchanged on edit.</param>
/// <param name="Visibility">The raw visibility: optional on create (private), required on edit.</param>
public sealed record HabitInput(string? Name, string? Description, string? ActivityType, string? Visibility);
