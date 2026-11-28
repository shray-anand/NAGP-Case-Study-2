namespace TeamPulse.Tracking.Application.Habits;

/// <summary>
/// The only habit fields Event Tracking reads from Habit's answer (research R10). It never reads or
/// keeps the habit's name (FR-037, D17).
/// </summary>
/// <param name="OwnedByCaller">Whether the caller owns the habit, so may log it.</param>
/// <param name="Status">The habit's status: only <c>active</c> accepts entries.</param>
/// <param name="ActivityType">The habit's activity type, stored on the entry (FR-017).</param>
/// <param name="CreatedAt">When the habit was created, for the logging window.</param>
public sealed record HabitSnapshot(bool OwnedByCaller, string Status, string ActivityType, DateTimeOffset CreatedAt);
