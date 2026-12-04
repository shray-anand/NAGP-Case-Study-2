namespace TeamPulse.Notification.Rules;

/// <summary>
/// An active habit with no entry, done or missed, for a reminder's day: one item of a reminder's
/// <c>openHabits</c> (data-model.md sections 7 and 8).
/// </summary>
/// <param name="HabitId">The habit.</param>
/// <param name="ActivityType">Its activity type.</param>
public sealed record OpenHabit(Guid HabitId, string ActivityType);
