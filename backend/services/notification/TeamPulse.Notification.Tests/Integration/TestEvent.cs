using System.Globalization;
using System.Text.Json.Nodes;
using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>A consumed event's triple and <c>data</c>, valid against its schema in <c>contracts/events/</c>.</summary>
/// <param name="Source">The event's source.</param>
/// <param name="DetailType">The event's detail type.</param>
/// <param name="Data">The envelope's <c>data</c>.</param>
public sealed record TestEvent(string Source, string DetailType, JsonObject Data)
{
    #region Public methods

    /// <summary>A <c>HabitCreated</c>.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="activityType">The activity type.</param>
    /// <returns>The event.</returns>
    public static TestEvent HabitCreated(Guid userId, Guid habitId, string activityType = "hydration") => new(
        EventCatalog.HabitSource,
        "HabitCreated",
        new JsonObject
        {
            ["habitId"] = Id(habitId),
            ["userId"] = Id(userId),
            ["teamId"] = Id(Guid.NewGuid()),
            ["activityType"] = activityType,
            ["visibility"] = "private",
        });

    /// <summary>A <c>HabitArchived</c>.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="activityType">The activity type.</param>
    /// <returns>The event.</returns>
    public static TestEvent HabitArchived(Guid userId, Guid habitId, string activityType = "hydration")
    {
        var created = HabitCreated(userId, habitId, activityType);
        return created with { DetailType = "HabitArchived" };
    }

    /// <summary>A <c>HabitCompleted</c>.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="activityType">The activity type.</param>
    /// <returns>The event.</returns>
    public static TestEvent HabitCompleted(Guid userId, Guid habitId, string activityType = "hydration") => new(
        EventCatalog.HabitSource,
        "HabitCompleted",
        new JsonObject
        {
            ["habitId"] = Id(habitId),
            ["userId"] = Id(userId),
            ["teamId"] = Id(Guid.NewGuid()),
            ["activityType"] = activityType,
        });

    /// <summary>An <c>ActivityLogged</c>.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="day">The activity's day.</param>
    /// <param name="status"><c>done</c> or <c>missed</c>.</param>
    /// <returns>The event.</returns>
    public static TestEvent ActivityLogged(Guid userId, Guid habitId, DateOnly day, string status = "done") => new(
        EventCatalog.TrackingSource,
        "ActivityLogged",
        new JsonObject
        {
            ["activityId"] = Id(Guid.NewGuid()),
            ["habitId"] = Id(habitId),
            ["userId"] = Id(userId),
            ["teamId"] = Id(Guid.NewGuid()),
            ["activityType"] = "hydration",
            ["status"] = status,
            ["previousStatus"] = null,
            ["activityDate"] = Date(day),
        });

    /// <summary>A <c>ReminderDue</c> for <paramref name="day"/> at 17:00 UTC.</summary>
    /// <param name="day">The run's day.</param>
    /// <returns>The event.</returns>
    public static TestEvent ReminderDue(DateOnly day) => new(
        EventCatalog.SchedulerSource,
        "ReminderDue",
        new JsonObject { ["scheduledAt"] = Date(day) + "T17:00:00Z" });

    /// <summary>A <c>StreakUpdated</c>.</summary>
    /// <param name="userId">The owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="current">The current streak.</param>
    /// <param name="longest">The longest streak; <paramref name="current"/> when null.</param>
    /// <returns>The event.</returns>
    public static TestEvent StreakUpdated(Guid userId, Guid habitId, int current, int? longest = null) => new(
        EventCatalog.TrackingSource,
        "StreakUpdated",
        new JsonObject
        {
            ["userId"] = Id(userId),
            ["teamId"] = Id(Guid.NewGuid()),
            ["habitId"] = Id(habitId),
            ["currentStreak"] = current,
            ["longestStreak"] = longest ?? current,
        });

    /// <summary>A <c>BadgeAwarded</c>.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="badgeId">The badge.</param>
    /// <returns>The event.</returns>
    public static TestEvent BadgeAwarded(Guid userId, string badgeId) => new(
        EventCatalog.ChallengeSource,
        "BadgeAwarded",
        new JsonObject { ["userId"] = Id(userId), ["badgeId"] = badgeId });

    /// <summary>A <c>ChallengeJoined</c>.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="teamId">The member's team.</param>
    /// <param name="start">The challenge's first day.</param>
    /// <param name="end">The challenge's last day.</param>
    /// <returns>The event.</returns>
    public static TestEvent ChallengeJoined(Guid userId, Guid challengeId, Guid teamId, DateOnly start, DateOnly end) => new(
        EventCatalog.ChallengeSource,
        "ChallengeJoined",
        new JsonObject
        {
            ["challengeId"] = Id(challengeId),
            ["userId"] = Id(userId),
            ["teamId"] = Id(teamId),
            ["activityType"] = "exercise",
            ["startDate"] = Date(start),
            ["endDate"] = Date(end),
            ["target"] = 20,
            ["joinedOn"] = Date(start),
        });

    /// <summary>A <c>ChallengeProgressUpdated</c>.</summary>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="teamId">The team.</param>
    /// <param name="percent">The team's percent complete.</param>
    /// <param name="participants">The team's participants.</param>
    /// <returns>The event.</returns>
    public static TestEvent ChallengeProgressUpdated(Guid challengeId, Guid teamId, int percent, int participants) => new(
        EventCatalog.ChallengeSource,
        "ChallengeProgressUpdated",
        new JsonObject
        {
            ["challengeId"] = Id(challengeId),
            ["teamId"] = Id(teamId),
            ["score"] = percent,
            ["percentComplete"] = percent,
            ["participants"] = participants,
        });

    /// <summary>A lower-case UUID.</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The text.</returns>
    public static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>A date as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The text.</returns>
    public static string Date(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    #endregion
}
