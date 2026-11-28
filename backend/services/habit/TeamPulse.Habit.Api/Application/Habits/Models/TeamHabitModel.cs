using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits.Models;

/// <summary>
/// A teammate's shared habit (US5). No owner, no entries, no dates (FR-011, constitution Principle I).
/// </summary>
/// <param name="Id">The habit ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, or null for none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Status">Active or completed; archived habits are never listed.</param>
public sealed record TeamHabitModel(Guid Id, string Name, string? Description, string ActivityType, string Status)
{
    #region Public methods

    /// <summary>The team view of <paramref name="habit"/>.</summary>
    /// <param name="habit">The habit.</param>
    /// <returns>The model.</returns>
    public static TeamHabitModel From(Habit habit)
    {
        ArgumentNullException.ThrowIfNull(habit);
        return new TeamHabitModel(habit.Id, habit.Name.Value, habit.Description?.Value, habit.ActivityType.Value, habit.Status.Value);
    }

    #endregion
}
