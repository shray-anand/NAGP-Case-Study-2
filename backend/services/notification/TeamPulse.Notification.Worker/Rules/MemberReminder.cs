namespace TeamPulse.Notification.Rules;

/// <summary>One member's reminder for a day: the open habits, sorted by habit identifier (data-model.md section 7).</summary>
/// <param name="UserId">The member.</param>
/// <param name="OpenHabits">At least one open habit.</param>
public sealed record MemberReminder(Guid UserId, IReadOnlyList<OpenHabit> OpenHabits);
