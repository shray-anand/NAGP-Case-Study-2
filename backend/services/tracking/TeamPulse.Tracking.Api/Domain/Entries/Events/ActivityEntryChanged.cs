using TeamPulse.Tracking.Domain.Common;

namespace TeamPulse.Tracking.Domain.Entries.Events;

/// <summary>
/// An entry was created or its status changed. Published as <c>ActivityLogged</c> (data-model.md
/// section 5). A no-op (the same status again) raises nothing.
/// </summary>
/// <param name="EntryId">The entry, the event's <c>activityId</c>.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="OwnerId">The entry's owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">The habit's activity type.</param>
/// <param name="Status">The status after this change.</param>
/// <param name="PreviousStatus">The status before it, or null for a new entry.</param>
/// <param name="ActivityDate">The member's calendar day.</param>
public sealed record ActivityEntryChanged(
    Guid EntryId,
    Guid HabitId,
    Guid OwnerId,
    Guid TeamId,
    ActivityType ActivityType,
    EntryStatus Status,
    EntryStatus? PreviousStatus,
    DateOnly ActivityDate) : IDomainEvent;
