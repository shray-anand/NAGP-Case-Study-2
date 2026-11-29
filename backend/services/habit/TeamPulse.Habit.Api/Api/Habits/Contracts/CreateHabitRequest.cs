namespace TeamPulse.Habits.Api.Habits.Contracts;

/// <summary><c>CreateHabitRequest</c> in the contract. Every field is validated by the handler.</summary>
/// <param name="Name">The name.</param>
/// <param name="Description">The description; empty or absent means none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Visibility">The visibility; absent means private.</param>
public sealed record CreateHabitRequest(string? Name, string? Description, string? ActivityType, string? Visibility);
