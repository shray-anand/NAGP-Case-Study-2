using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits.Events;

/// <summary>A member archived a habit, from active or completed. Published as <c>HabitArchived</c> (data-model.md section 5).</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="OwnerId">The owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The habit's activity type.</param>
/// <param name="Visibility">The visibility at the time of the event.</param>
public sealed record HabitArchived(Guid HabitId, Guid OwnerId, Guid TeamId, ActivityType ActivityType, Visibility Visibility) : IDomainEvent;
