using System.Collections.Concurrent;
using System.Reflection;
using Amazon.CloudWatchLogs;
using Amazon.CloudWatchLogs.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Delivery;
using TeamPulse.Notification.Events;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The two sinks (research R9, D27): the OTLP sink's own provider, resource and record shape, and
/// the CloudWatch sink's stream and <c>PutLogEvents</c>, each turning its failures into
/// <see cref="SinkFailedException"/>.
/// </summary>
public sealed class SinkTests
{
    #region Tests

    /// <summary>
    /// Research R9: one record per entry, with the resource <c>service.name=notification</c> and
    /// <c>teampulse.log_stream=notifications</c>, the entry JSON as the message, and the four
    /// attributes; the host's logging never sees it.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task The_otlp_sink_writes_one_record_on_its_own_stream()
    {
        var exporter = new CapturingExporter();
        using var hostLogs = new CapturingLoggerProvider();
        using var host = new ServiceCollection().AddLogging(l => l.AddProvider(hostLogs)).BuildServiceProvider();
        host.GetRequiredService<ILoggerFactory>().CreateLogger("host").LogInformation("host log");
        var time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero));
        using var sink = new OtlpNotificationSink(
            new NotificationLogOptions { Target = "otlp", FlushTimeoutMs = 5000 },
            time,
            otel => otel.AddProcessor(new SimpleLogRecordExportProcessor(exporter)));
        var entry = NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "first-step");

        await sink.WriteAsync(entry, TestContext.Current.CancellationToken);

        var record = Assert.Single(exporter.Records);
        Assert.Equal(entry.ToJson(time.GetUtcNow()), record.Message);
        Assert.Equal(OtlpNotificationSink.Category, record.Category);
        Assert.Equal(entry.NotificationId, record.Attributes["notificationId"]);
        Assert.Equal("badge-awarded", record.Attributes["kind"]);
        Assert.Equal(entry.UserId.ToString("D"), record.Attributes["userId"]);
        Assert.Equal("sink-test", record.Attributes["correlationId"]);
        Assert.Equal("notification", record.Resource["service.name"]);
        Assert.Equal("notifications", record.Resource["teampulse.log_stream"]);
        Assert.Single(hostLogs.Entries);
        Assert.DoesNotContain(hostLogs.Entries, e => e.Category == OtlpNotificationSink.Category);
    }

    /// <summary>Research R9: a flush that doesn't finish within the timeout is a sink failure.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_failed_flush_is_a_sink_failure()
    {
        var exporter = new CapturingExporter { Delay = TimeSpan.FromSeconds(3) };
        using var sink = new OtlpNotificationSink(
            new NotificationLogOptions { Target = "otlp", FlushTimeoutMs = 500 },
            TimeProvider.System,
            otel => otel.AddProcessor(new BatchLogRecordExportProcessor(exporter)));

        await Assert.ThrowsAsync<SinkFailedException>(
            () => sink.WriteAsync(NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "first-step"), TestContext.Current.CancellationToken));
    }

    /// <summary>Research R9: the CloudWatch sink creates its stream once and sends each entry's JSON to the log group.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task The_cloudwatch_sink_creates_its_stream_once()
    {
        var logs = FakeCloudWatch.Create();
        var time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 4, 17, 0, 0, TimeSpan.Zero));
        using var sink = new CloudWatchNotificationSink(
            (IAmazonCloudWatchLogs)logs, new NotificationLogOptions { Target = "cloudwatch", LogGroupName = "/teampulse/notifications" }, time);
        var first = NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "first-step");
        var second = NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "streak-7");

        await sink.WriteAsync(first, TestContext.Current.CancellationToken);
        await sink.WriteAsync(second, TestContext.Current.CancellationToken);

        var created = Assert.Single(logs.Streams);
        Assert.Equal("/teampulse/notifications", created.LogGroupName);
        Assert.StartsWith("notification/", created.LogStreamName, StringComparison.Ordinal);
        Assert.Equal(2, logs.Puts.Count);
        Assert.All(logs.Puts, p => Assert.Equal("/teampulse/notifications", p.LogGroupName));
        Assert.All(logs.Puts, p => Assert.Equal(sink.StreamName, p.LogStreamName));
        Assert.Equal(first.ToJson(time.GetUtcNow()), Assert.Single(logs.Puts.First().LogEvents).Message);
    }

    /// <summary>Research R9: a stream that already exists is used; a service error is a sink failure.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_cloudwatch_error_is_a_sink_failure()
    {
        var logs = FakeCloudWatch.Create();
        logs.CreateError = new ResourceAlreadyExistsException("exists");
        using var sink = new CloudWatchNotificationSink(
            (IAmazonCloudWatchLogs)logs, new NotificationLogOptions { Target = "cloudwatch", LogGroupName = "/g" }, TimeProvider.System);
        await sink.WriteAsync(NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "first-step"), TestContext.Current.CancellationToken);
        Assert.Single(logs.Puts);

        logs.PutError = new AmazonCloudWatchLogsException("throttled");
        var failure = await Assert.ThrowsAsync<SinkFailedException>(
            () => sink.WriteAsync(NotificationEntry.BadgeAwarded(Cause(), Guid.NewGuid(), "first-step"), TestContext.Current.CancellationToken));
        Assert.IsType<AmazonCloudWatchLogsException>(failure.InnerException);
    }

    #endregion

    #region Private methods

    /// <summary>A causing event.</summary>
    private static EventMessage Cause() => new(
        EventCatalog.ChallengeSource, "BadgeAwarded", Guid.NewGuid(), 1, DateTimeOffset.UtcNow, "sink-test", null, new object());

    #endregion

    #region Nested types

    /// <summary>One exported record, copied at export time (records are pooled).</summary>
    /// <param name="Category">The record's category.</param>
    /// <param name="Message">The formatted message.</param>
    /// <param name="Attributes">The attributes.</param>
    /// <param name="Resource">The provider's resource attributes.</param>
    public sealed record ExportedRecord(
        string? Category, string? Message, IReadOnlyDictionary<string, object?> Attributes, IReadOnlyDictionary<string, object> Resource);

    /// <summary>Copies every exported record, optionally after a delay.</summary>
    private sealed class CapturingExporter : BaseExporter<LogRecord>
    {
        /// <summary>The exported records.</summary>
        private readonly ConcurrentQueue<ExportedRecord> _records = new();

        /// <summary>How long each export takes.</summary>
        public TimeSpan Delay { get; init; }

        /// <summary>The exported records.</summary>
        public IReadOnlyList<ExportedRecord> Records => [.. _records];

        /// <summary>Copies the batch.</summary>
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            if (Delay > TimeSpan.Zero)
            {
                Thread.Sleep(Delay);
            }

            var resource = ParentProvider.GetResource().Attributes.ToDictionary(a => a.Key, a => a.Value);
            foreach (var record in batch)
            {
                var attributes = (record.Attributes ?? []).ToDictionary(a => a.Key, a => a.Value);
                _records.Enqueue(new ExportedRecord(record.CategoryName, record.FormattedMessage, attributes, resource));
            }

            return ExportResult.Success;
        }
    }

    /// <summary>A CloudWatch Logs client that records stream creations and puts, and can fail either.</summary>
    public class FakeCloudWatch : DispatchProxy
    {
        /// <summary>The streams created.</summary>
        public ConcurrentQueue<CreateLogStreamRequest> Streams { get; } = new();

        /// <summary>The puts.</summary>
        public ConcurrentQueue<PutLogEventsRequest> Puts { get; } = new();

        /// <summary>The error stream creation fails with, or null.</summary>
        public Exception? CreateError { get; set; }

        /// <summary>The error puts fail with, or null.</summary>
        public Exception? PutError { get; set; }

        /// <summary>Creates the fake.</summary>
        public static FakeCloudWatch Create() => (FakeCloudWatch)(object)Create<IAmazonCloudWatchLogs, FakeCloudWatch>();

        /// <summary>Records the calls; anything else is not expected.</summary>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IAmazonCloudWatchLogs.CreateLogStreamAsync):
                    Streams.Enqueue((CreateLogStreamRequest)args![0]!);
                    return CreateError is { } create
                        ? Task.FromException<CreateLogStreamResponse>(create)
                        : Task.FromResult(new CreateLogStreamResponse());
                case nameof(IAmazonCloudWatchLogs.PutLogEventsAsync):
                    if (PutError is { } put)
                    {
                        return Task.FromException<PutLogEventsResponse>(put);
                    }

                    Puts.Enqueue((PutLogEventsRequest)args![0]!);
                    return Task.FromResult(new PutLogEventsResponse());
                case nameof(IDisposable.Dispose):
                    return null;
                default:
                    throw new NotSupportedException(targetMethod?.Name);
            }
        }
    }

    #endregion
}
