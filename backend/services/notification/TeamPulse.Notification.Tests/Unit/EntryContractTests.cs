using System.Text.Json;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Rules;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>
/// An entry of each kind matches <c>contracts/notifications/notification-entry.schema.json</c>
/// (FR-020, data-model.md section 8), carries <c>traceId</c> only when the cause had a
/// <c>traceparent</c>, and has no member beyond the schema's.
/// </summary>
public sealed class EntryContractTests
{
    #region Constants and fields

    /// <summary>The entry schema.</summary>
    private static readonly Lazy<EventSchema> Schema =
        new(() => ContractSchema.LoadJsonSchema("contracts", "notifications", "notification-entry.schema.json"));

    /// <summary>A traceparent.</summary>
    private const string Traceparent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";

    /// <summary>When the sink writes.</summary>
    private static readonly DateTimeOffset DeliveredAt = new(2026, 12, 4, 17, 0, 1, 234, TimeSpan.Zero);

    /// <summary>The members every entry has, in schema order.</summary>
    private static readonly string[] Members =
        ["schemaVersion", "notificationId", "kind", "userId", "about", "details", "deliveredAt", "eventId", "correlationId"];

    #endregion

    #region Tests

    /// <summary>FR-020: an entry of every kind, with and without a trace, matches the schema exactly.</summary>
    /// <param name="withTrace">Whether the cause had a traceparent.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Every_kind_matches_the_entry_schema(bool withTrace)
    {
        foreach (var entry in Entries(withTrace ? Traceparent : null))
        {
            var json = Parse(entry.ToJson(DeliveredAt));
            Assert.Empty(Schema.Value.Check(json));

            var names = json.EnumerateObject().Select(p => p.Name).ToList();
            Assert.Equal(withTrace ? [.. Members, "traceId"] : Members, names);
            if (withTrace)
            {
                Assert.Equal("0af7651916cd43dd8448eb211c80319c", json.GetProperty("traceId").GetString());
            }

            Assert.Equal("2026-12-04T17:00:01.234Z", json.GetProperty("deliveredAt").GetString());
        }
    }

    /// <summary>Data-model.md section 8: each kind's details hold exactly its fields.</summary>
    [Fact]
    public void Details_hold_exactly_the_kinds_fields()
    {
        var expected = new Dictionary<string, string[]>
        {
            [NotificationKind.Reminder] = ["openHabits"],
            [NotificationKind.StreakMilestone] = ["habitId", "milestone", "activityType"],
            [NotificationKind.BadgeAwarded] = ["badgeId"],
            [NotificationKind.ChallengeJoined] = ["challengeId", "activityType", "startDate", "endDate", "target"],
            [NotificationKind.TeamMilestone] = ["challengeId", "teamId", "milestone", "percentComplete", "participants"],
        };
        foreach (var entry in Entries(null))
        {
            var details = Parse(entry.ToJson(DeliveredAt)).GetProperty("details");
            Assert.Equal(expected[entry.Kind], details.EnumerateObject().Select(p => p.Name));
        }
    }

    /// <summary>Data-model.md section 8: <c>about</c> is the reminder's day, otherwise the cause's UTC date.</summary>
    [Fact]
    public void About_is_the_reminder_day_or_the_causes_date()
    {
        var cause = Cause(null, new DateTimeOffset(2026, 12, 3, 23, 30, 0, TimeSpan.FromHours(-2)));
        var reminder = NotificationEntry.Reminder(cause, Guid.NewGuid(), new DateOnly(2026, 11, 30), [new OpenHabit(Guid.NewGuid(), "sleep")]);
        var badge = NotificationEntry.BadgeAwarded(cause, Guid.NewGuid(), "first-step");

        Assert.Equal(new DateOnly(2026, 11, 30), reminder.About);
        Assert.Equal(new DateOnly(2026, 12, 4), badge.About);
    }

    /// <summary>A streak milestone leaves <c>activityType</c> out when it isn't known, and still matches the schema.</summary>
    [Fact]
    public void A_streak_milestone_without_an_activity_type_matches_the_schema()
    {
        var entry = NotificationEntry.StreakMilestone(Cause(null), Guid.NewGuid(), Guid.NewGuid(), 3, null);
        var json = Parse(entry.ToJson(DeliveredAt));

        Assert.Empty(Schema.Value.Check(json));
        Assert.False(json.GetProperty("details").TryGetProperty("activityType", out _));
    }

    #endregion

    #region Private methods

    /// <summary>One entry of each kind.</summary>
    private static IEnumerable<NotificationEntry> Entries(string? traceparent)
    {
        var cause = Cause(traceparent);
        var user = Guid.NewGuid();
        var challenge = new ChallengeJoinedData(
            Guid.NewGuid(), user, Guid.NewGuid(), "hydration", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), 20, new DateOnly(2026, 12, 4));
        var progress = new ChallengeProgressUpdatedData(Guid.NewGuid(), Guid.NewGuid(), 40, 50, 3);
        yield return NotificationEntry.Reminder(
            cause, user, new DateOnly(2026, 12, 4), [new OpenHabit(Guid.NewGuid(), "exercise"), new OpenHabit(Guid.NewGuid(), "sleep")]);
        yield return NotificationEntry.StreakMilestone(cause, user, Guid.NewGuid(), 7, "mindfulness");
        yield return NotificationEntry.BadgeAwarded(cause, user, "first-step");
        yield return NotificationEntry.ChallengeJoined(cause, challenge);
        yield return NotificationEntry.TeamMilestone(cause, user, progress, 50);
    }

    /// <summary>A causing event.</summary>
    private static EventMessage Cause(string? traceparent, DateTimeOffset? occurredAt = null) => new(
        EventCatalog.ChallengeSource,
        "BadgeAwarded",
        Guid.NewGuid(),
        1,
        occurredAt ?? new DateTimeOffset(2026, 12, 4, 16, 59, 0, TimeSpan.Zero),
        "test-correlation-1",
        traceparent,
        new object());

    /// <summary>Parses JSON.</summary>
    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    #endregion
}
