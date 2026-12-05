using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>
/// The <c>data</c> of <c>HabitArchived</c> and <c>HabitCompleted</c>, which both close a habit for
/// reminders (data-model.md section 1). Each has its own reader mirroring its schema:
/// <c>habit-archived.schema.json</c> requires <c>visibility</c>, <c>habit-completed.schema.json</c>
/// has none (research R4).
/// </summary>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">Its owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">One of <see cref="EventCatalog.ActivityTypes"/>.</param>
/// <param name="Visibility"><c>private</c> or <c>team-shared</c> for an archive; null for a completion.</param>
public sealed record HabitClosedData(Guid HabitId, Guid UserId, Guid TeamId, string ActivityType, string? Visibility)
{
    #region Public methods

    /// <summary>Reads and checks the <c>data</c> of <c>HabitArchived</c>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static HabitClosedData? ReadArchived(JsonElement data, out string? problem) => Read(data, withVisibility: true, out problem);

    /// <summary>Reads and checks the <c>data</c> of <c>HabitCompleted</c>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static HabitClosedData? ReadCompleted(JsonElement data, out string? problem) => Read(data, withVisibility: false, out problem);

    #endregion

    #region Private methods

    /// <summary>Reads the shared members, and <c>visibility</c> when the schema has it.</summary>
    private static HabitClosedData? Read(JsonElement data, bool withVisibility, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new HabitClosedData(
            reader.Uuid("habitId"),
            reader.Uuid("userId"),
            reader.Uuid("teamId"),
            reader.Enum("activityType", EventCatalog.ActivityTypes),
            withVisibility ? reader.Enum("visibility", EventCatalog.Visibilities) : null);
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
