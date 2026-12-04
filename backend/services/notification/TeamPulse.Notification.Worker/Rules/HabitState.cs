namespace TeamPulse.Notification.Rules;

/// <summary>The worker's copy of one habit, as the reminder rule reads it (data-model.md section 1).</summary>
/// <param name="UserId">The owner.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="ActivityType">Its activity type.</param>
/// <param name="CreatedOn">The UTC date of its <c>HabitCreated</c>; null on a tombstone that arrived first.</param>
/// <param name="Active">Whether it is active (never closed).</param>
public sealed record HabitState(Guid UserId, Guid HabitId, string ActivityType, DateOnly? CreatedOn, bool Active);
