using TeamPulse.Tracking.Application.Entries.Models;

namespace TeamPulse.Tracking.Api.Entries.Contracts;

/// <summary><c>ActivityEntry</c> in the contract (contracts/openapi/tracking.yaml): one day of one habit, with no habit name.</summary>
/// <param name="Id">The entry.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="ActivityType">The habit's activity type.</param>
/// <param name="ActivityDate">The member's calendar day.</param>
/// <param name="Status">Done or missed.</param>
/// <param name="PreviousStatus">The status before the last change, or null.</param>
/// <param name="UpdatedAt">When the status last changed.</param>
public sealed record ActivityEntryResponse(
    Guid Id, Guid HabitId, string ActivityType, DateOnly ActivityDate, string Status, string? PreviousStatus, DateTimeOffset UpdatedAt)
{
    #region Public methods

    /// <summary>The response for <paramref name="entry"/>.</summary>
    /// <param name="entry">The use case's model.</param>
    /// <returns>The response.</returns>
    public static ActivityEntryResponse From(ActivityEntryModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ActivityEntryResponse(
            entry.Id, entry.HabitId, entry.ActivityType, entry.ActivityDate, entry.Status, entry.PreviousStatus, entry.UpdatedAt);
    }

    #endregion
}
