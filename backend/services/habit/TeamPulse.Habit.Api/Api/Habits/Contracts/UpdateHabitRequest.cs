namespace TeamPulse.Habits.Api.Habits.Contracts;

/// <summary><c>UpdateHabitRequest</c> in the contract. Every field is validated by the handler.</summary>
/// <param name="Name">The name.</param>
/// <param name="Description">The description; empty, null or absent clears it.</param>
/// <param name="Visibility">The visibility.</param>
/// <param name="ActivityType">Optional; must equal the stored type.</param>
public sealed record UpdateHabitRequest(string? Name, string? Description, string? Visibility, string? ActivityType);
