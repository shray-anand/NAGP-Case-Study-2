namespace TeamPulse.Tracking.Tests.Integration;

/// <summary>An <c>ActivityEntry</c> response body, as tests read it back.</summary>
/// <param name="Id">The entry.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="ActivityDate">The day.</param>
/// <param name="Status">The status.</param>
/// <param name="PreviousStatus">The previous status.</param>
/// <param name="UpdatedAt">When the status last changed.</param>
public sealed record EntryDto(Guid Id, Guid HabitId, string ActivityType, DateOnly ActivityDate, string Status, string? PreviousStatus, DateTimeOffset UpdatedAt);
