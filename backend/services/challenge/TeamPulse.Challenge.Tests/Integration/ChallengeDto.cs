namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>The <c>Challenge</c> response, as tests read it.</summary>
/// <param name="Id">The challenge ID.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description, or null.</param>
/// <param name="ActivityType">The activity type.</param>
/// <param name="StartDate">The first day.</param>
/// <param name="EndDate">The last day.</param>
/// <param name="Target">The target.</param>
/// <param name="Status">The status on the caller's day.</param>
/// <param name="LastDayToJoin">The last day to join.</param>
/// <param name="Joined">Whether the caller joined.</param>
/// <param name="CanJoin">Whether the caller can join.</param>
public sealed record ChallengeDto(
    Guid Id,
    string Name,
    string? Description,
    string ActivityType,
    DateOnly StartDate,
    DateOnly EndDate,
    int Target,
    string Status,
    DateOnly LastDayToJoin,
    bool Joined,
    bool CanJoin);
