using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Application.Entries.Models;

/// <summary>
/// One day of one habit, as the use cases return it (research R11). No habit name: Event Tracking
/// doesn't hold one, and the app joins names from the Habit API.
/// </summary>
/// <param name="Id">The entry.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="ActivityType">The habit's activity type.</param>
/// <param name="ActivityDate">The member's calendar day.</param>
/// <param name="Status">Done or missed.</param>
/// <param name="PreviousStatus">The status before the last change, or null.</param>
/// <param name="UpdatedAt">When the status last changed.</param>
public sealed record ActivityEntryModel(
    Guid Id, Guid HabitId, string ActivityType, DateOnly ActivityDate, string Status, string? PreviousStatus, DateTimeOffset UpdatedAt)
{
    #region Public methods

    /// <summary>The model of <paramref name="entry"/>.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The model.</returns>
    public static ActivityEntryModel From(ActivityEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ActivityEntryModel(
            entry.Id, entry.HabitId, entry.ActivityType.Value, entry.ActivityDate, entry.Status.Value, entry.PreviousStatus?.Value, entry.UpdatedAt);
    }

    #endregion
}
