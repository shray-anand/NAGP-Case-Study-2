using System.Globalization;
using System.Text.Json.Nodes;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Rules;

namespace TeamPulse.Notification.Delivery;

/// <summary>
/// One notification for one member, written by a sink as a structured log entry (data-model.md
/// section 8, <c>contracts/notifications/notification-entry.schema.json</c>, D7, D27). Only the
/// factory methods below build one, each from typed fields, so an entry can hold opaque identifiers
/// and categorical content only (constitution Principle I, research R18). The sink sets
/// <c>deliveredAt</c> when it writes (<see cref="ToJson"/>).
/// </summary>
public sealed class NotificationEntry
{
    #region Constants and fields

    /// <summary>The entry's <c>schemaVersion</c>.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The kind's fields, built by the factory method.</summary>
    private readonly JsonObject _details;

    #endregion

    #region Constructors

    /// <summary>Creates an entry from its cause; the factory methods supply the kind's fields.</summary>
    private NotificationEntry(string kind, string notificationId, Guid userId, DateOnly about, JsonObject details, EventMessage cause)
    {
        Kind = kind;
        NotificationId = notificationId;
        UserId = userId;
        About = about;
        _details = details;
        EventId = cause.EventId;
        CorrelationId = cause.CorrelationId;
        TraceId = cause.TraceId;
    }

    #endregion

    #region Properties

    /// <summary><c>NotificationEntry.notificationId</c>: the identity, from <see cref="NotificationIds"/>.</summary>
    public string NotificationId { get; }

    /// <summary><c>NotificationEntry.kind</c>: one of <see cref="NotificationKind"/>.</summary>
    public string Kind { get; }

    /// <summary><c>NotificationEntry.userId</c>: the member the notification is for.</summary>
    public Guid UserId { get; }

    /// <summary><c>NotificationEntry.about</c>: a reminder's day, otherwise the UTC date of the cause's <c>occurredAt</c>.</summary>
    public DateOnly About { get; }

    /// <summary><c>NotificationEntry.eventId</c>: the causing event's <c>eventId</c>.</summary>
    public Guid EventId { get; }

    /// <summary><c>NotificationEntry.correlationId</c>: the causing event's <c>correlationId</c>.</summary>
    public string CorrelationId { get; }

    /// <summary><c>NotificationEntry.traceId</c>: from the causing event's <c>traceparent</c>, or null without one.</summary>
    public string? TraceId { get; }

    /// <summary><c>NotificationEntry.details</c>: exactly the kind's fields, as a copy.</summary>
    public JsonObject Details => (JsonObject)_details.DeepClone();

    #endregion

    #region Public methods

    /// <summary>A reminder: the member's open habits on <paramref name="day"/>, sorted by habit (US1).</summary>
    /// <param name="cause">The <c>ReminderDue</c> message.</param>
    /// <param name="userId">The member.</param>
    /// <param name="day">The run's day.</param>
    /// <param name="openHabits">At least one open habit, sorted by <see cref="OpenHabit.HabitId"/>.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="ArgumentException"><paramref name="openHabits"/> is empty.</exception>
    public static NotificationEntry Reminder(EventMessage cause, Guid userId, DateOnly day, IReadOnlyList<OpenHabit> openHabits)
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentNullException.ThrowIfNull(openHabits);
        if (openHabits.Count == 0)
        {
            throw new ArgumentException("A reminder lists at least one open habit.", nameof(openHabits));
        }

        var habits = new JsonArray();
        foreach (var habit in openHabits)
        {
            habits.Add(new JsonObject { ["habitId"] = NotificationIds.Id(habit.HabitId), ["activityType"] = habit.ActivityType });
        }

        return new NotificationEntry(
            NotificationKind.Reminder, NotificationIds.Reminder(userId, day), userId, day, new JsonObject { ["openHabits"] = habits }, cause);
    }

    /// <summary>A habit's streak reached <paramref name="milestone"/> days (US2).</summary>
    /// <param name="cause">The <c>StreakUpdated</c> message.</param>
    /// <param name="userId">The habit's owner.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="milestone">The milestone reached.</param>
    /// <param name="activityType">The habit's activity type, when the worker knows it.</param>
    /// <returns>The entry.</returns>
    public static NotificationEntry StreakMilestone(EventMessage cause, Guid userId, Guid habitId, int milestone, string? activityType)
    {
        ArgumentNullException.ThrowIfNull(cause);
        var details = new JsonObject { ["habitId"] = NotificationIds.Id(habitId), ["milestone"] = milestone };
        if (activityType is not null)
        {
            details["activityType"] = activityType;
        }

        return new NotificationEntry(
            NotificationKind.StreakMilestone, NotificationIds.StreakMilestone(habitId, milestone), userId, cause.OccurredOn, details, cause);
    }

    /// <summary>A member earned a badge (US2).</summary>
    /// <param name="cause">The <c>BadgeAwarded</c> message.</param>
    /// <param name="userId">The member.</param>
    /// <param name="badgeId">The badge's slug.</param>
    /// <returns>The entry.</returns>
    public static NotificationEntry BadgeAwarded(EventMessage cause, Guid userId, string badgeId)
    {
        ArgumentNullException.ThrowIfNull(cause);
        return new NotificationEntry(
            NotificationKind.BadgeAwarded, NotificationIds.BadgeAwarded(userId, badgeId), userId, cause.OccurredOn,
            new JsonObject { ["badgeId"] = badgeId }, cause);
    }

    /// <summary>A member joined a challenge: its identifier, activity type, dates and target, never its name (US3).</summary>
    /// <param name="cause">The <c>ChallengeJoined</c> message.</param>
    /// <param name="data">Its data.</param>
    /// <returns>The entry.</returns>
    public static NotificationEntry ChallengeJoined(EventMessage cause, ChallengeJoinedData data)
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentNullException.ThrowIfNull(data);
        return new NotificationEntry(
            NotificationKind.ChallengeJoined,
            NotificationIds.ChallengeJoined(data.UserId, data.ChallengeId),
            data.UserId,
            cause.OccurredOn,
            new JsonObject
            {
                ["challengeId"] = NotificationIds.Id(data.ChallengeId),
                ["activityType"] = data.ActivityType,
                ["startDate"] = NotificationIds.Date(data.StartDate),
                ["endDate"] = NotificationIds.Date(data.EndDate),
                ["target"] = data.Target,
            },
            cause);
    }

    /// <summary>A team of 3 or more reached <paramref name="milestone"/> percent, for one participant (US3).</summary>
    /// <param name="cause">The <c>ChallengeProgressUpdated</c> message.</param>
    /// <param name="userId">The participant.</param>
    /// <param name="data">The team's progress.</param>
    /// <param name="milestone">The milestone reached.</param>
    /// <returns>The entry.</returns>
    public static NotificationEntry TeamMilestone(EventMessage cause, Guid userId, ChallengeProgressUpdatedData data, int milestone)
    {
        ArgumentNullException.ThrowIfNull(cause);
        ArgumentNullException.ThrowIfNull(data);
        return new NotificationEntry(
            NotificationKind.TeamMilestone,
            NotificationIds.TeamMilestone(userId, data.ChallengeId, milestone),
            userId,
            cause.OccurredOn,
            new JsonObject
            {
                ["challengeId"] = NotificationIds.Id(data.ChallengeId),
                ["teamId"] = NotificationIds.Id(data.TeamId),
                ["milestone"] = milestone,
                ["percentComplete"] = data.PercentComplete,
                ["participants"] = data.Participants,
            },
            cause);
    }

    /// <summary>The entry as written: every field of the schema, with <c>deliveredAt</c>.</summary>
    /// <param name="deliveredAt">When the sink writes it.</param>
    /// <returns>The entry's JSON text.</returns>
    public string ToJson(DateTimeOffset deliveredAt)
    {
        var entry = new JsonObject
        {
            ["schemaVersion"] = SchemaVersion,
            ["notificationId"] = NotificationId,
            ["kind"] = Kind,
            ["userId"] = NotificationIds.Id(UserId),
            ["about"] = NotificationIds.Date(About),
            ["details"] = Details,
            ["deliveredAt"] = deliveredAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            ["eventId"] = NotificationIds.Id(EventId),
            ["correlationId"] = CorrelationId,
        };
        if (TraceId is not null)
        {
            entry["traceId"] = TraceId;
        }

        return entry.ToJsonString();
    }

    #endregion
}
