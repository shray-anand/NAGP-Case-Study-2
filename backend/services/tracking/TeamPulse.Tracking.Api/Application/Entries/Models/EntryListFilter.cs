using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Application.Entries.Models;

/// <summary>The validated filters of the entry list (data-model.md section 2 "Lists").</summary>
/// <param name="HabitId">One habit, or null for all; another member's habit simply matches nothing.</param>
/// <param name="ActivityType">The activity type, or null for every type.</param>
/// <param name="Status">Done or missed, or null for both.</param>
/// <param name="From">The first day, inclusive.</param>
/// <param name="To">The last day, inclusive.</param>
public sealed record EntryListFilter(Guid? HabitId, ActivityType? ActivityType, EntryStatus? Status, DateOnly From, DateOnly To);
