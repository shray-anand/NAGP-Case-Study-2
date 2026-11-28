using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits.Events;

/// <summary>A member completed a habit for good. Published as <c>HabitCompleted</c> (data-model.md section 5).</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="OwnerId">The owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The habit's activity type.</param>
public sealed record HabitCompleted(Guid HabitId, Guid OwnerId, Guid TeamId, ActivityType ActivityType) : IDomainEvent;
