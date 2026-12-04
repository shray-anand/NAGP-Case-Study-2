using Amazon.SQS.Model;
using TeamPulse.BuildingBlocks.Persistence.Outbox;
using TeamPulse.BuildingBlocks.Testing;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// What the worker writes stays categorical (FR-022 to FR-024, SC-005): habit names, challenge
/// names, emails and tokens never reach a notification entry, an operational log entry or a
/// dead-letter message's error attributes, even when a malformed event carries them; operational
/// log entries carry only the fields of data-model.md section 13, never an entry's <c>details</c>.
/// A dead-lettered message keeps its body unchanged by design (D22), so only its attributes are
/// scanned.
/// </summary>
/// <param name="factory">The worker.</param>
public sealed class LogPrivacyTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Constants and fields

    /// <summary>The operational log events and their fields beyond the defaults (data-model.md section 13).</summary>
    private static readonly Dictionary<string, string[]> LogFields = new(StringComparer.Ordinal)
    {
        ["event_processed"] = ["eventId", "detailType", "correlationId", "outcome", "durationMs"],
        ["event_rejected"] = ["detailType", "correlationId", "errorMessage"],
        ["event_processing_failed"] = ["eventId", "detailType", "correlationId", "receiveCount", "retryInSeconds", "errorKind"],
        ["notification_delivered"] = ["notificationId", "kind", "eventId", "correlationId"],
        ["delivery_claim_lost"] = ["notificationId", "kind"],
        ["reminder_run_completed"] = ["day", "members", "reminded", "alreadyReminded", "durationMs", "correlationId"],
        ["queue_receive_failed"] = ["errorKind"],
        ["dead_letter_send_failed"] = ["eventId", "errorKind"],
    };

    #endregion

    #region Tests

    /// <summary>
    /// SC-005, FR-024: every handler runs, and malformed events carry a habit name, a challenge name,
    /// an email and a token in extra or invalid properties; none of them appears in an entry, a log
    /// entry or a dead-letter error attribute.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task No_sensitive_value_reaches_entries_logs_or_dead_letter_errors()
    {
        factory.Start();
        var scan = new SensitiveValueScan();
        var habitName = scan.Register($"Morning run by the lake {Guid.NewGuid():N}");
        var challengeName = scan.Register($"December step-up {Guid.NewGuid():N}");
        var email = scan.Register($"walker.{Guid.NewGuid():N}@example.com");
        var token = scan.RegisterToken(TestTokens.Instance.Create());

        await DriveEveryHandlerAsync();

        var user = Guid.NewGuid();
        var named = TestEvent.HabitCreated(user, Guid.NewGuid());
        named.Data["name"] = habitName;
        var badType = TestEvent.HabitCreated(user, Guid.NewGuid(), activityType: email);
        var badBadge = TestEvent.BadgeAwarded(user, token);
        var day = new DateOnly(2026, 12, 1);
        var challenge = TestEvent.ChallengeJoined(user, Guid.NewGuid(), Guid.NewGuid(), day, day.AddDays(6));
        challenge.Data["challengeName"] = challengeName;
        foreach (var malformed in new[] { named, badType, badBadge, challenge })
        {
            await factory.SendAsync(malformed, correlationId: $"test-privacy-{Guid.NewGuid():N}");
        }

        await factory.SendRawAsync($"not an event: {email} {token}");
        await factory.WaitUntilDrainedAsync();
        IReadOnlyList<Message> deadLetters = [];
        await NotificationWorkerFactory.WaitForAsync(
            async () => (deadLetters = await factory.PeekDeadLettersAsync()).Count >= 5,
            what: "the five malformed messages in the dead-letter queue");

        var written = factory.Sink.Entries
            .Select(e => new BusEntry("notification-entry", e.Entry.Kind, e.Json, "notifications", DateTimeOffset.UtcNow));
        var attributes = deadLetters
            .Select(m => new BusEntry(
                "dead-letter",
                "attributes",
                string.Join('\n', m.MessageAttributes.Select(a => $"{a.Key}={a.Value.StringValue}")),
                "notification-dlq",
                DateTimeOffset.UtcNow));
        scan.AssertClean(factory.Logs.Entries, written.Concat(attributes));
        Assert.All(deadLetters, m => Assert.Equal("InvalidEvent", m.MessageAttributes["ErrorCode"].StringValue));
    }

    /// <summary>
    /// FR-024, data-model.md section 13: each worker log event carries only its documented fields,
    /// and no log entry carries an entry's <c>details</c> or an activity type.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Log_entries_carry_only_the_documented_fields()
    {
        factory.Start();
        await DriveEveryHandlerAsync();
        await factory.SendRawAsync("{}");
        await factory.WaitUntilDrainedAsync();

        var workerLogs = factory.Logs.Entries.Where(l => l.Category.StartsWith("TeamPulse.Notification", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(workerLogs);
        foreach (var log in workerLogs)
        {
            var name = log.EventId.Name ?? string.Empty;
            Assert.True(LogFields.TryGetValue(name, out var allowed), $"[{log.Category}] logs an undocumented event '{name}'");
            var fields = log.State.Select(p => p.Key).Where(k => k != "{OriginalFormat}");
            Assert.All(fields, field => Assert.Contains(field, allowed));
            Assert.DoesNotContain("hydration", log.AllText, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("exercise", log.AllText, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains(workerLogs, l => l.EventId.Name == "notification_delivered");
        Assert.Contains(workerLogs, l => l.EventId.Name == "event_rejected");
        foreach (var entry in factory.Sink.Entries)
        {
            var details = entry.Document.GetProperty("details").GetRawText();
            Assert.All(factory.Logs.Entries, log => Assert.DoesNotContain(details, log.AllText, StringComparison.Ordinal));
        }
    }

    #endregion

    #region Private methods

    /// <summary>Sends one event of every type the worker handles, each producing an entry where it can, and waits for them.</summary>
    private async Task DriveEveryHandlerAsync()
    {
        var user = Guid.NewGuid();
        var habit = Guid.NewGuid();
        var closed = Guid.NewGuid();
        var completed = Guid.NewGuid();
        var today = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime);
        var created = new DateTimeOffset(today.AddDays(-3).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        foreach (var id in new[] { habit, closed, completed })
        {
            await factory.SendAsync(TestEvent.HabitCreated(user, id), occurredAt: created);
        }

        var challenge = Guid.NewGuid();
        var team = Guid.NewGuid();
        var members = new[] { user, Guid.NewGuid(), Guid.NewGuid() };
        await factory.SendAllAndDrainAsync(
            [
                TestEvent.ActivityLogged(user, closed, today.AddDays(-1)),
                TestEvent.HabitArchived(user, closed),
                TestEvent.HabitCompleted(user, completed),
                TestEvent.StreakUpdated(user, habit, 7),
                TestEvent.BadgeAwarded(user, "first-step"),
                .. members.Select(m => TestEvent.ChallengeJoined(m, challenge, team, today, today.AddDays(13))),
            ]);
        await factory.SendAllAndDrainAsync(
            TestEvent.ChallengeProgressUpdated(challenge, team, 55, 3),
            TestEvent.ReminderDue(today));
        Assert.NotEmpty(factory.Sink.For("reminder", user));
        Assert.NotEmpty(factory.Sink.For("team-milestone", user));
    }

    #endregion
}
