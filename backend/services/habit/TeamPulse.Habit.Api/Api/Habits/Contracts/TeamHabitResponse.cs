using TeamPulse.Habits.Application.Habits.Models;

namespace TeamPulse.Habits.Api.Habits.Contracts;

/// <summary><c>TeamHabit</c> in the contract: a teammate's shared habit, with no owner and no entries.</summary>
/// <param name="Id">The habit ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, or null for none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Status">Active or completed.</param>
public sealed record TeamHabitResponse(Guid Id, string Name, string? Description, string ActivityType, string Status)
{
    #region Public methods

    /// <summary>The response for <paramref name="habit"/>.</summary>
    /// <param name="habit">The use case's model.</param>
    /// <returns>The response.</returns>
    public static TeamHabitResponse From(TeamHabitModel habit)
    {
        ArgumentNullException.ThrowIfNull(habit);
        return new TeamHabitResponse(habit.Id, habit.Name, habit.Description, habit.ActivityType, habit.Status);
    }

    #endregion
}
