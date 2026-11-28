namespace TeamPulse.Habits.Application;

/// <summary>
/// <c>TeamHabit</c> in the contract (US5): a teammate's shared habit. No owner, no entries, no dates
/// (FR-011, constitution Principle I).
/// </summary>
/// <param name="Id">The habit ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, or null for none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Status">Active or completed; archived habits are never listed.</param>
public sealed record TeamHabitView(Guid Id, string Name, string? Description, string ActivityType, string Status);
