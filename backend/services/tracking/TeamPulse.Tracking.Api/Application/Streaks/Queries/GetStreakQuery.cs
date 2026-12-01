namespace TeamPulse.Tracking.Application.Streaks.Queries;

/// <summary>Read one habit's streak: the raw values, validated by <see cref="GetStreakHandler"/>.</summary>
/// <param name="HabitId">The habit, from the route.</param>
/// <param name="Today">The raw <c>today</c>: the member's calendar day.</param>
public sealed record GetStreakQuery(Guid HabitId, string? Today);
