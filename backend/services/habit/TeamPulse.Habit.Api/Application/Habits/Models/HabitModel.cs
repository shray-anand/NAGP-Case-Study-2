using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Application.Habits.Models;

/// <summary>
/// One habit as its owner or a teammate sees it: what the use cases return (research R8). There is no
/// owner identifier (FR-011); <see cref="OwnedByCaller"/> tells the app which controls to show and
/// tells Event Tracking whether the caller may log.
/// </summary>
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
public sealed record HabitModel(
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

    /// <summary>The model of <paramref name="habit"/> for a caller who owns it or not.</summary>
    /// <param name="habit">The habit.</param>
    /// <param name="ownedByCaller">Whether the caller owns it.</param>
    /// <returns>The model.</returns>
    public static HabitModel From(Habit habit, bool ownedByCaller)
    {
        ArgumentNullException.ThrowIfNull(habit);
        return new HabitModel(
            habit.Id,
            habit.Name.Value,
            habit.Description?.Value,
            habit.ActivityType.Value,
            habit.Visibility.Value,
            habit.Status.Value,
            habit.CreatedAt,
            habit.CompletedOn,
            habit.ArchivedAt,
            ownedByCaller);
    }

    #endregion
}
