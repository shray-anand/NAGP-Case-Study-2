using TeamPulse.Habits.Domain.Common;

namespace TeamPulse.Habits.Domain.Habits.Events;

/// <summary>A member created a habit. Published as <c>HabitCreated</c> (data-model.md section 5).</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="OwnerId">The owner, the creator's token <c>sub</c>.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The habit's activity type.</param>
/// <param name="Visibility">The visibility at creation.</param>
public sealed record HabitCreated(Guid HabitId, Guid OwnerId, Guid TeamId, ActivityType ActivityType, Visibility Visibility) : IDomainEvent;
