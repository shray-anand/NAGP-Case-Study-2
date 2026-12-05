using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>The <c>data</c> of <c>ActivityLogged</c>, mirroring <c>contracts/events/activity-logged.schema.json</c> (research R4).</summary>
/// <param name="ActivityId">The day entry.</param>
/// <param name="HabitId">The habit.</param>
/// <param name="UserId">Its owner.</param>
/// <param name="TeamId">The owner's team.</param>
/// <param name="ActivityType">One of <see cref="EventCatalog.ActivityTypes"/>.</param>
/// <param name="Status"><c>done</c> or <c>missed</c>.</param>
/// <param name="PreviousStatus">The status before this change, or null for a first entry.</param>
/// <param name="ActivityDate">The day the entry is for.</param>
public sealed record ActivityLoggedData(
    Guid ActivityId,
    Guid HabitId,
    Guid UserId,
    Guid TeamId,
    string ActivityType,
    string Status,
    string? PreviousStatus,
    DateOnly ActivityDate)
{
    #region Public methods

    /// <summary>Reads and checks <paramref name="data"/>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem, naming the path and the check; null when valid.</param>
    /// <returns>The data, or null after a problem.</returns>
    public static ActivityLoggedData? Read(JsonElement data, out string? problem)
    {
        var reader = new StrictObject(data, "data");
        var result = new ActivityLoggedData(
            reader.Uuid("activityId"),
            reader.Uuid("habitId"),
            reader.Uuid("userId"),
            reader.Uuid("teamId"),
            reader.Enum("activityType", EventCatalog.ActivityTypes),
            reader.Enum("status", EventCatalog.Statuses),
            reader.NullableEnum("previousStatus", EventCatalog.Statuses),
            reader.Date("activityDate"));
        reader.RejectUndeclared();
        problem = reader.FirstProblem;
        return problem is null ? result : null;
    }

    #endregion
}
