namespace TeamPulse.Habits.Tests.Integration;

/// <summary>A <c>Habit</c> response body, as tests read it back.</summary>
/// <param name="Id">The habit ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="Visibility">The visibility.</param>
/// <param name="Status">The status.</param>
/// <param name="CreatedAt">The creation time.</param>
/// <param name="CompletedOn">The completion date.</param>
/// <param name="ArchivedAt">The archive time.</param>
/// <param name="OwnedByCaller">Whether the caller owns it.</param>
public sealed record HabitDto(
    Guid Id,
    string Name,
    string? Description,
    string ActivityType,
    string Visibility,
    string Status,
    DateTimeOffset CreatedAt,
    DateOnly? CompletedOn,
    DateTimeOffset? ArchivedAt,
    bool OwnedByCaller);
