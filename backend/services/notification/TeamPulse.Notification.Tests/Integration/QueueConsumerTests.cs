using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Events;
using TeamPulse.Notification.Messaging;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The queue consumer against ElasticMQ (research R3): delete on success, the dead-letter queue for
/// never-retry failures, backoff and redrive for retryable ones, the heartbeat, bounded concurrency
/// and a graceful stop. Each test hosts the worker with its own queues and a <see cref="ScriptedHandler"/>.
/// </summary>
/// <param name="dynamo">The assembly's DynamoDB Local container.</param>
/// <param name="queues">The assembly's ElasticMQ container.</param>
public sealed class QueueConsumerTests(DynamoDbContainerFixture dynamo, ElasticMqContainerFixture queues)
{
    #region Tests

    /// <summary>Research R3: a handled message is deleted and logged as <c>event_processed</c> with its outcome.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_processed_message_is_deleted_and_logged()
    {
        var handler = new ScriptedHandler((_, _) => Task.FromResult(ProcessingOutcome.Applied));
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f => f.Handlers = [handler]);
        factory.Start();

        var eventId = await factory.SendEventAsync(EventCatalog.HabitSource, "HabitCreated", HabitCreated(), correlationId: "consumer-ok-1");
        await factory.WaitUntilDrainedAsync();
        await NotificationWorkerFactory.WaitForAsync(() => factory.Logs.WithEvent("event_processed").Count == 1, what: "event_processed");

        Assert.Single(handler.Calls);
        var log = Assert.Single(factory.Logs.WithEvent("event_processed"));
        Assert.Equal(eventId, log["eventId"]);
        Assert.Equal("HabitCreated", log["detailType"]);
        Assert.Equal("consumer-ok-1", log["correlationId"]);
        Assert.Equal("applied", log["outcome"]);
        Assert.Empty(await factory.PeekDeadLettersAsync());
    }

    /// <summary>
    /// Research R3, data-model.md section 10: a never-retry message goes to the dead-letter queue in
    /// one receive, body unchanged, with <c>ErrorCode: InvalidEvent</c> and a <c>RequestID</c>, and other
    /// messages keep flowing.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_never_retry_message_is_dead_lettered_at_once()
    {
        var handler = new ScriptedHandler((_, _) => Task.FromResult(ProcessingOutcome.Applied));
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f => f.Handlers = [handler]);
        factory.Start();

        var data = HabitCreated();
        data["habitId"] = "zz-not-a-uuid-zz";
        var invalid = NotificationWorkerFactory.EventBody(EventCatalog.HabitSource, "HabitCreated", data, correlationId: "consumer-bad-1");
        var unhandled = NotificationWorkerFactory.EventBody(EventCatalog.ChallengeSource, "BadgeAwarded", new JsonObject
        {
            ["userId"] = Guid.NewGuid().ToString("D"),
            ["badgeId"] = "first-step",
        });
        await factory.SendRawAsync(invalid);
        await factory.SendRawAsync(unhandled);
        await factory.SendEventAsync(EventCatalog.HabitSource, "HabitCreated", HabitCreated());
        await factory.WaitUntilDrainedAsync();

        Assert.Single(handler.Calls);
        var dead = await factory.PeekDeadLettersAsync();
        Assert.Equal(2, dead.Count);
        var moved = Assert.Single(dead, m => m.Body == invalid);
        Assert.Equal("InvalidEvent", moved.MessageAttributes["ErrorCode"].StringValue);
        Assert.True(Guid.TryParse(moved.MessageAttributes["RequestID"].StringValue, out _));
        Assert.Equal("data.habitId: is not a valid uuid", moved.MessageAttributes["ErrorMessage"].StringValue);
        var noHandler = Assert.Single(dead, m => m.Body == unhandled);
        Assert.Equal(MessageDispatcher.NoHandlerProblem, noHandler.MessageAttributes["ErrorMessage"].StringValue);

        var rejected = factory.Logs.WithEvent("event_rejected");
        Assert.Equal(2, rejected.Count);
        Assert.Contains(rejected, r => (string?)r["correlationId"] == "consumer-bad-1" && (string?)r["detailType"] == "HabitCreated");
        Assert.DoesNotContain(rejected, r => r.AllText.Contains("zz-not-a-uuid-zz", StringComparison.Ordinal));
    }

    /// <summary>
    /// Research R3: a retryable failure leaves the message, sets its visibility by the backoff
    /// (retries after about 2, 4, 8 and 16 s, not the full timeout), and after the 5th receive the
    /// redrive moves it to the dead-letter queue with no <c>ErrorCode</c>.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_retryable_failure_backs_off_then_redrives()
    {
        var calls = new ConcurrentQueue<long>();
        var handler = new ScriptedHandler((_, _) =>
        {
            calls.Enqueue(Stopwatch.GetTimestamp());
            throw new RetryableFailure(RetryableFailure.StoreUnavailable);
        });
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f => f.Handlers = [handler]);
        factory.Start();

        var body = NotificationWorkerFactory.EventBody(EventCatalog.HabitSource, "HabitCreated", HabitCreated());
        await factory.SendRawAsync(body);
        await NotificationWorkerFactory.WaitForAsync(
            async () => (await factory.PeekDeadLettersAsync()).Count == 1, TimeSpan.FromSeconds(150), "the redrive");

        Assert.Equal(ElasticMqContainerFixture.MaxReceiveCount, handler.Calls.Count);
        var times = calls.ToArray();
        var firstGap = Stopwatch.GetElapsedTime(times[0], times[1]);
        Assert.InRange(firstGap.TotalSeconds, 1.5, 15);

        var failures = factory.Logs.WithEvent("event_processing_failed");
        Assert.Equal([1, 2, 3, 4, 5], failures.Select(f => (int)f["receiveCount"]!));
        Assert.Equal([2, 4, 8, 16, 32], failures.Select(f => (int)f["retryInSeconds"]!));
        Assert.All(failures, f => Assert.Equal("store_unavailable", f["errorKind"]));

        var dead = Assert.Single(await factory.PeekDeadLettersAsync());
        Assert.Equal(body, dead.Body);
        Assert.False(dead.MessageAttributes?.ContainsKey("ErrorCode") ?? false);
    }

    /// <summary>Research R3: a handler that runs longer than the visibility timeout isn't received again (heartbeat).</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_long_handler_is_not_received_twice()
    {
        var handler = new ScriptedHandler(async (_, _) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(8));
            return ProcessingOutcome.Applied;
        });
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f =>
        {
            f.Handlers = [handler];
            f.ConfigureQueue = options => options.VisibilityOverride = TimeSpan.FromSeconds(3);
        });
        factory.Start();

        await factory.SendEventAsync(EventCatalog.HabitSource, "HabitCreated", HabitCreated());
        await factory.WaitUntilDrainedAsync(TimeSpan.FromSeconds(60));

        Assert.Single(handler.Calls);
    }

    /// <summary>Research R3: at most <c>Queue__MaxConcurrency</c> handlers run at once.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Concurrency_is_bounded()
    {
        var handler = new ScriptedHandler(async (_, _) =>
        {
            await Task.Delay(400);
            return ProcessingOutcome.Applied;
        });
        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f =>
        {
            f.Handlers = [handler];
            f.Settings["Queue:MaxConcurrency"] = "3";
        });
        factory.Start();

        for (var i = 0; i < 15; i++)
        {
            await factory.SendEventAsync(EventCatalog.HabitSource, "HabitCreated", HabitCreated());
        }

        await factory.WaitUntilDrainedAsync(TimeSpan.FromSeconds(60));

        Assert.Equal(15, handler.Calls.Count);
        Assert.InRange(handler.MaxRunning, 2, 3);
    }

    /// <summary>Research R3: stopping the host lets a handler in flight finish and delete its message, and leaves the rest.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Stopping_lets_handlers_in_flight_finish()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finished = 0;
        var handler = new ScriptedHandler(async (_, _) =>
        {
            started.TrySetResult();
            await release.Task;
            Interlocked.Increment(ref finished);
            return ProcessingOutcome.Applied;
        });
        var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f =>
        {
            f.Handlers = [handler];
            f.Settings["Queue:MaxConcurrency"] = "1";
        });
        factory.Start();

        await factory.SendEventAsync(EventCatalog.HabitSource, "HabitCreated", HabitCreated());
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await factory.SendEventAsync(EventCatalog.HabitSource, "HabitCreated", HabitCreated());

        var stopping = factory.DisposeAsync().AsTask();
        await Task.Delay(1000, TestContext.Current.CancellationToken);
        Assert.False(stopping.IsCompleted);
        release.SetResult();
        await stopping.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.Equal(1, finished);
        Assert.Single(handler.Calls);
        Assert.Equal(1, await queues.CountAsync(factory.QueueUrl, TestContext.Current.CancellationToken));
    }

    #endregion

    #region Private methods

    /// <summary>Valid <c>HabitCreated</c> data.</summary>
    private static JsonObject HabitCreated() => new()
    {
        ["habitId"] = Guid.NewGuid().ToString("D"),
        ["userId"] = Guid.NewGuid().ToString("D"),
        ["teamId"] = Guid.NewGuid().ToString("D"),
        ["activityType"] = "hydration",
        ["visibility"] = "private",
    };

    #endregion
}
