using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>The <c>data</c> of <c>StreakUpdated</c>, mirroring <c>contracts/events/streak-updated.schema.json</c> (research R4).</summary>
/// <param name="UserId">The habit's owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="CurrentStreak">Consecutive done days up to the last logged day, from 0.</param>
/// <param name="LongestStreak">The longest streak so far, from 0.</param>
public sealed record StreakUpdatedData(Guid UserId, Guid TeamId, Guid HabitId, int CurrentStreak, int LongestStreak)
{
    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static StreakUpdatedData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new StreakUpdatedData(
            reader.Uuid("userId"),
            reader.Uuid("teamId"),
            reader.Uuid("habitId"),
            reader.Integer("currentStreak", 0),
            reader.Integer("longestStreak", 0));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
