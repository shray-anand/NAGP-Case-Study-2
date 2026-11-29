using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits.Models;

/// <summary>The validated filters of a habit list (data-model.md section 1 "Lists").</summary>
/// <param name="Search">Text the name must contain, ignoring case; null for no search.</param>
/// <param name="ActivityType">The activity type; null for every type.</param>
/// <param name="Statuses">The statuses to list; the team list ignores it.</param>
public sealed record HabitListFilter(string? Search, ActivityType? ActivityType, IReadOnlyList<HabitStatus> Statuses);
