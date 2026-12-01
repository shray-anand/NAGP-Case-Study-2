using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Application.Streaks.Models;

/// <summary>One stored streak and the habit it belongs to, as the streak store returns it.</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="Snapshot">The stored values.</param>
public sealed record StoredStreak(Guid HabitId, StreakSnapshot Snapshot);
