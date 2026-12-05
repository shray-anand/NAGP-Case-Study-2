using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>The <c>data</c> of <c>HabitCreated</c>, mirroring <c>contracts/events/habit-created.schema.json</c> (research R4).</summary>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">Its owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">One of <see cref="EventCatalog.ActivityTypes"/>.</param>
/// <param name="Visibility"><c>private</c> or <c>team-shared</c>.</param>
public sealed record HabitCreatedData(Guid HabitId, Guid UserId, Guid TeamId, string ActivityType, string Visibility)
{
    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static HabitCreatedData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new HabitCreatedData(
            reader.Uuid("habitId"),
            reader.Uuid("userId"),
            reader.Uuid("teamId"),
            reader.Enum("activityType", EventCatalog.ActivityTypes),
            reader.Enum("visibility", EventCatalog.Visibilities));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
