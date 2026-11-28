namespace TeamPulse.Habits.Api.Habits.Contracts;

/// <summary><c>SetHabitStatusRequest</c> in the contract.</summary>
/// <param name="Status">Completed or archived.</param>
public sealed record SetHabitStatusRequest(string? Status);
