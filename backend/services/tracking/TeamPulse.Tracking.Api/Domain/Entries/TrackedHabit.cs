namespace TeamPulse.Tracking.Domain.Entries;

/// <summary>
/// What Event Tracking knows about a habit when a member logs it: Habit's answer to the member's own
/// lookup (research R10). Habit owns habits, so Tracking never stores this; it only decides with it.
/// It carries no name (FR-037, D17).
/// </summary>
/// <param name="Id">The habit.</param>
/// <param name="ActivityType">The habit's activity type, stored on the entry (FR-017).</param>
/// <param name="IsActive">Whether the habit still accepts entries.</param>
/// <param name="OwnedByCaller">Whether the member asking owns the habit.</param>
/// <param name="CreatedAt">When the habit was created, for the logging window.</param>
public sealed record TrackedHabit(Guid Id, ActivityType ActivityType, bool IsActive, bool OwnedByCaller, DateTimeOffset CreatedAt);
