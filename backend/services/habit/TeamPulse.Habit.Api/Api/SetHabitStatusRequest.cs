namespace TeamPulse.Habits.Api;

/// <summary><c>SetHabitStatusRequest</c> in the contract.</summary>
/// <param name="Status">Completed or archived.</param>
public sealed record SetHabitStatusRequest(string? Status);
