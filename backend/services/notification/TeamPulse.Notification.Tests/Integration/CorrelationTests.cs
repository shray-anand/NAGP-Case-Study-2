using System.Collections.Concurrent;
using System.Diagnostics;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// Following a notification back to its cause (spec US4 scenario 1, FR-022): every entry carries the
/// causing event's <c>eventId</c>, <c>correlationId</c> and trace, the worker's consumer span
/// continues the envelope's <c>traceparent</c>, and reminders carry the run's IDs, not a habit's.
/// </summary>
public sealed class CorrelationTests : IClassFixture<NotificationWorkerFactory>, IDisposable
{
    #region Constants and fields

    /// <summary>The worker.</summary>
    private readonly NotificationWorkerFactory _factory;

    /// <summary>Listens to the worker's activity source for the whole test.</summary>
    private readonly ActivityListener _listener;

    /// <summary>The worker's stopped spans.</summary>
    private readonly ConcurrentQueue<Activity> _spans = new();

    #endregion

    #region Constructors

    /// <summary>Creates the test and starts listening to the worker's spans.</summary>
    /// <param name="factory">The worker.</param>
    public CorrelationTests(NotificationWorkerFactory factory)
    {
        _factory = factory;
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == NotificationTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = _spans.Enqueue,
        };
        ActivitySource.AddActivityListener(_listener);
    }

    #endregion

    #region Tests

    /// <summary>
    /// US4 scenario 1: a streak, a badge and a join confirmation each carry their own cause's
    /// <c>eventId</c>, <c>correlationId</c> and <c>traceId</c>, and each event's consumer span is a
    /// child of the span its <c>traceparent</c> names.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Entries_and_spans_follow_the_causing_event()
    {
        _factory.Start();
        var user = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 1);
        var causes = new (TestEvent Event, string Kind)[]
        {
            (TestEvent.StreakUpdated(user, Guid.NewGuid(), 3), "streak-milestone"),
            (TestEvent.BadgeAwarded(user, "first-step"), "badge-awarded"),
            (TestEvent.ChallengeJoined(user, Guid.NewGuid(), Guid.NewGuid(), day, day.AddDays(13)), "challenge-joined"),
        };

        var sent = new List<(string Kind, Guid EventId, string CorrelationId, ActivityTraceId TraceId, ActivitySpanId ParentId)>();
        foreach (var (cause, kind) in causes)
        {
            var traceId = ActivityTraceId.CreateRandom();
            var parentId = ActivitySpanId.CreateRandom();
            var correlationId = $"test-trace-{Guid.NewGuid():N}";
            var eventId = await _factory.SendAsync(cause, correlationId, traceparent: $"00-{traceId.ToHexString()}-{parentId.ToHexString()}-01");
            sent.Add((kind, eventId, correlationId, traceId, parentId));
        }

        await _factory.WaitUntilDrainedAsync();

        foreach (var (kind, eventId, correlationId, traceId, parentId) in sent)
        {
            var entry = Assert.Single(_factory.Sink.For(kind, user));
            Assert.Equal(eventId, entry.Entry.EventId);
            Assert.Equal(correlationId, entry.Entry.CorrelationId);
            Assert.Equal(traceId.ToHexString(), entry.Document.GetProperty("traceId").GetString());
            Assert.Equal(TestEvent.Id(eventId), entry.Document.GetProperty("eventId").GetString());
            Assert.Equal(correlationId, entry.Document.GetProperty("correlationId").GetString());

            await NotificationWorkerFactory.WaitForAsync(() => _spans.Any(s => s.TraceId == traceId), what: $"the {kind} consumer span");
            var span = Assert.Single(_spans, s => s.TraceId == traceId);
            Assert.Equal(parentId, span.ParentSpanId);
            Assert.Equal(ActivityKind.Consumer, span.Kind);
            Assert.Equal(eventId, span.GetTagItem("eventId"));
            Assert.Equal(correlationId, span.GetTagItem("correlationId"));
        }
    }

    /// <summary>
    /// US4 scenario 1, reminders: the reminder carries the <c>ReminderDue</c> event's IDs and trace,
    /// not those of the request that created the habit.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_reminder_carries_the_runs_ids()
    {
        _factory.Start();
        var user = Guid.NewGuid();
        var day = DateOnly.FromDateTime(_factory.Clock.GetUtcNow().UtcDateTime);
        await _factory.SendAsync(
            TestEvent.HabitCreated(user, Guid.NewGuid()),
            correlationId: "test-habit-request",
            occurredAt: new DateTimeOffset(day.AddDays(-2).ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero),
            traceparent: $"00-{ActivityTraceId.CreateRandom().ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        await _factory.WaitUntilDrainedAsync();

        var traceId = ActivityTraceId.CreateRandom();
        var correlationId = $"test-run-{Guid.NewGuid():N}";
        var run = await _factory.SendAsync(
            TestEvent.ReminderDue(day),
            correlationId,
            traceparent: $"00-{traceId.ToHexString()}-{ActivitySpanId.CreateRandom().ToHexString()}-01");
        await _factory.WaitUntilDrainedAsync();

        var reminder = Assert.Single(_factory.Sink.For("reminder", user));
        Assert.Equal(run, reminder.Entry.EventId);
        Assert.Equal(correlationId, reminder.Entry.CorrelationId);
        Assert.Equal(traceId.ToHexString(), reminder.Entry.TraceId);
    }

    /// <summary>FR-022: an event without a <c>traceparent</c> gives an entry without <c>traceId</c> and a root consumer span.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Without_a_traceparent_the_entry_has_no_trace()
    {
        _factory.Start();
        var user = Guid.NewGuid();
        var eventId = await _factory.SendAsync(TestEvent.BadgeAwarded(user, "first-step"));
        await _factory.WaitUntilDrainedAsync();

        var entry = Assert.Single(_factory.Sink.For("badge-awarded", user));
        Assert.Null(entry.Entry.TraceId);
        Assert.False(entry.Document.TryGetProperty("traceId", out _));
        await NotificationWorkerFactory.WaitForAsync(() => _spans.Any(s => Equals(s.GetTagItem("eventId"), eventId)), what: "the consumer span");
        var span = Assert.Single(_spans, s => Equals(s.GetTagItem("eventId"), eventId));
        Assert.Equal(default, span.ParentSpanId);
    }

    /// <summary>Stops listening to the worker's spans.</summary>
    public void Dispose() => _listener.Dispose();

    #endregion
}
