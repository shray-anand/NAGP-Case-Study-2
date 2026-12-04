using System.Text.Json;

namespace TeamPulse.Notification.Events;

/// <summary>
/// The nine <c>(source, detail-type, schemaVersion)</c> triples the worker accepts, each with the
/// reader of its <c>data</c> (contracts/notification-delivery.md, "Accepted messages"; data-model.md
/// section 9), and the enum values the consumed schemas share. Anything else is a never-retry
/// failure (research R4).
/// </summary>
public static class EventCatalog
{
    #region Constants and fields

    /// <summary>The Habit service's events.</summary>
    public const string HabitSource = "teampulse.habit";

    /// <summary>The Event Tracking service's events.</summary>
    public const string TrackingSource = "teampulse.tracking";

    /// <summary>The Challenge service's and challenge-processor's events.</summary>
    public const string ChallengeSource = "teampulse.challenge";

    /// <summary>The schedule's events (research R10).</summary>
    public const string SchedulerSource = "teampulse.scheduler";

    /// <summary>The only <c>schemaVersion</c> of every accepted event.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The activity types, a copy of the canonical list in <c>contracts/openapi/habit.yaml</c>.</summary>
    public static readonly IReadOnlyList<string> ActivityTypes = ["exercise", "hydration", "sleep", "mindfulness", "nutrition"];

    /// <summary>A habit's visibilities.</summary>
    public static readonly IReadOnlyList<string> Visibilities = ["private", "team-shared"];

    /// <summary>A day entry's statuses.</summary>
    public static readonly IReadOnlyList<string> Statuses = ["done", "missed"];

    /// <summary>The accepted events and their <c>data</c> readers.</summary>
    private static readonly Dictionary<(string Source, string DetailType), DataReader> Readers = new()
    {
        [(HabitSource, "HabitCreated")] = (JsonElement d, out string? p) => HabitCreatedData.Read(d, out p),
        [(HabitSource, "HabitArchived")] = (JsonElement d, out string? p) => HabitClosedData.ReadArchived(d, out p),
        [(HabitSource, "HabitCompleted")] = (JsonElement d, out string? p) => HabitClosedData.ReadCompleted(d, out p),
        [(TrackingSource, "ActivityLogged")] = (JsonElement d, out string? p) => ActivityLoggedData.Read(d, out p),
        [(TrackingSource, "StreakUpdated")] = (JsonElement d, out string? p) => StreakUpdatedData.Read(d, out p),
        [(ChallengeSource, "ChallengeJoined")] = (JsonElement d, out string? p) => ChallengeJoinedData.Read(d, out p),
        [(ChallengeSource, "ChallengeProgressUpdated")] = (JsonElement d, out string? p) => ChallengeProgressUpdatedData.Read(d, out p),
        [(ChallengeSource, "BadgeAwarded")] = (JsonElement d, out string? p) => BadgeAwardedData.Read(d, out p),
        [(SchedulerSource, "ReminderDue")] = (JsonElement d, out string? p) => ReminderDueData.Read(d, out p),
    };

    #endregion

    #region Properties

    /// <summary>Every accepted <c>(source, detail-type)</c> pair, all at <see cref="SchemaVersion"/>.</summary>
    public static IReadOnlyCollection<(string Source, string DetailType)> Accepted => Readers.Keys;

    #endregion

    #region Public methods

    /// <summary>Reads <paramref name="data"/> for an accepted event.</summary>
    /// <param name="source">The event's <c>source</c>.</param>
    /// <param name="detailType">The event's <c>detail-type</c>.</param>
    /// <param name="schemaVersion">The envelope's <c>schemaVersion</c>.</param>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">Why the event isn't accepted, or its <c>data</c>'s first problem; null when valid.</param>
    /// <returns>The typed data, or null after a problem.</returns>
    public static object? ReadData(string source, string detailType, int schemaVersion, JsonElement data, out string? problem)
    {
        if (!Readers.TryGetValue((source, detailType), out var reader))
        {
            problem = "event: this source and detail-type are not accepted";
            return null;
        }

        if (schemaVersion != SchemaVersion)
        {
            problem = "detail.schemaVersion: this version is not accepted";
            return null;
        }

        return reader(data, out problem);
    }

    #endregion

    #region Nested types

    /// <summary>Reads one event's <c>data</c>.</summary>
    /// <param name="data">The envelope's <c>data</c>.</param>
    /// <param name="problem">The first problem; null when valid.</param>
    /// <returns>The typed data, or null after a problem.</returns>
    private delegate object? DataReader(JsonElement data, out string? problem);

    #endregion
}
