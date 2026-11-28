using TeamPulse.Habits.Application.Habits.Models;

namespace TeamPulse.Habits.Api.Habits.Contracts;

/// <summary><c>Habit</c> in the contract (contracts/openapi/habit.yaml). No owner identifier (FR-011).</summary>
/// <param name="Id">The habit ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, or null for none.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Visibility">The visibility.</param>
/// <param name="Status">The status.</param>
/// <param name="CreatedAt">When the habit was created.</param>
/// <param name="CompletedOn">The UTC completion date, or null.</param>
/// <param name="ArchivedAt">When the habit was archived, or null.</param>
/// <param name="OwnedByCaller">Whether the caller owns the habit.</param>
public sealed record HabitResponse(
    Guid Id,
    string Name,
    string? Description,
    string ActivityType,
    string Visibility,
    string Status,
    DateTimeOffset CreatedAt,
    DateOnly? CompletedOn,
    DateTimeOffset? ArchivedAt,
    bool OwnedByCaller)
{
    #region Public methods

    /// <summary>The response for <paramref name="habit"/>.</summary>
    /// <param name="habit">The use case's model.</param>
    /// <returns>The response.</returns>
    public static HabitResponse From(HabitModel habit)
    {
        ArgumentNullException.ThrowIfNull(habit);
        return new HabitResponse(
            habit.Id,
            habit.Name,
            habit.Description,
            habit.ActivityType,
            habit.Visibility,
            habit.Status,
            habit.CreatedAt,
            habit.CompletedOn,
            habit.ArchivedAt,
            habit.OwnedByCaller);
    }

    #endregion
}
