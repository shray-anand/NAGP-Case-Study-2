using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using Amazon.Runtime;
using Amazon.SQS;
using Amazon.SQS.Model;
using Microsoft.Extensions.Options;
using TeamPulse.BuildingBlocks.DynamoDb;
using TeamPulse.Notification.Delivery;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Consumes the notification queue (research R3): long polling, at most
/// <c>Queue__MaxConcurrency</c> messages handled at once, delete on success, the dead-letter queue
/// for never-retry failures, a shortened visibility for retryable ones, and a heartbeat while a
/// handler runs. On shutdown it stops receiving and lets handlers in flight finish; a message that
/// wasn't finished simply reappears, which idempotent handlers make harmless.
/// </summary>
public sealed class QueueConsumer : BackgroundService
{
    #region Constants and fields

    /// <summary>How long to wait after a failed receive.</summary>
    private static readonly TimeSpan ReceiveRetryDelay = TimeSpan.FromSeconds(2);

    /// <summary>The most messages one receive may return (an SQS limit).</summary>
    private const int MaxMessagesPerReceive = 10;

    /// <summary>The SQS client.</summary>
    private readonly IAmazonSQS _client;

    /// <summary>The settings.</summary>
    private readonly QueueOptions _options;

    /// <summary>Reads and routes messages.</summary>
    private readonly MessageDispatcher _dispatcher;

    /// <summary>Moves rejected messages aside.</summary>
    private readonly DeadLetterSender _deadLetters;

    /// <summary>The worker's operational logger.</summary>
    private readonly ILogger _logger;

    /// <summary>The handlers in flight.</summary>
    private readonly ConcurrentDictionary<Task, byte> _inFlight = new();

    #endregion

    #region Constructors

    /// <summary>Creates the consumer.</summary>
    /// <param name="client">The SQS client.</param>
    /// <param name="options">The validated settings.</param>
    /// <param name="dispatcher">Reads and routes messages.</param>
    /// <param name="deadLetters">Moves rejected messages to the dead-letter queue.</param>
    /// <param name="loggerFactory">Creates the <see cref="NotificationLog.Category"/> logger.</param>
    public QueueConsumer(
        IAmazonSQS client, IOptions<QueueOptions> options, MessageDispatcher dispatcher, DeadLetterSender deadLetters, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(deadLetters);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        _client = client;
        _options = options.Value;
        _dispatcher = dispatcher;
        _deadLetters = deadLetters;
        _logger = loggerFactory.CreateLogger(NotificationLog.Category);
    }

    #endregion

    #region Protected methods

    /// <summary>Receives while the host runs, then waits for the handlers in flight.</summary>
    /// <param name="stoppingToken">Fires when the host stops.</param>
    /// <returns>A task that completes when every handler started has finished.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var slots = new SemaphoreSlim(_options.MaxConcurrency, _options.MaxConcurrency);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await slots.WaitAsync(stoppingToken);
                var free = 1;
                while (free < MaxMessagesPerReceive && slots.Wait(0))
                {
                    free++;
                }

                var messages = await ReceiveAsync(free, stoppingToken);
                for (var unused = messages.Count; unused < free; unused++)
                {
                    slots.Release();
                }

                foreach (var message in messages)
                {
                    Track(ProcessAndReleaseAsync(message, slots));
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Stopping: no more receives.
        }

        await Task.WhenAll(_inFlight.Keys);
    }

    #endregion

    #region Private methods

    /// <summary>One long-polling receive; an empty list after a failure, which is logged and waited out.</summary>
    private async Task<IReadOnlyList<Message>> ReceiveAsync(int max, CancellationToken stoppingToken)
    {
        try
        {
            var response = await _client.ReceiveMessageAsync(
                new ReceiveMessageRequest
                {
                    QueueUrl = _options.Url,
                    MaxNumberOfMessages = max,
                    WaitTimeSeconds = _options.WaitTimeSeconds,
                    VisibilityTimeout = (int)Math.Ceiling(_options.Visibility.TotalSeconds),
                    MessageSystemAttributeNames = ["All"],
                },
                stoppingToken);
            return response.Messages ?? [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
        {
            NotificationLog.QueueReceiveFailed(_logger, ErrorKindOf(ex));
            await Task.Delay(ReceiveRetryDelay, stoppingToken);
            return [];
        }
    }

    /// <summary>Keeps a handler's task until it ends, so shutdown can wait for it.</summary>
    private void Track(Task task)
    {
        _inFlight.TryAdd(task, 0);
        _ = task.ContinueWith(done => _inFlight.TryRemove(done, out _), TaskScheduler.Default);
    }

    /// <summary>Handles one message and frees its slot.</summary>
    private async Task ProcessAndReleaseAsync(Message message, SemaphoreSlim slots)
    {
        try
        {
            await Task.Yield();
            await ProcessAsync(message);
        }
        catch (Exception)
        {
            // ProcessAsync handles its own failures; anything left leaves the message to reappear.
        }
        finally
        {
            slots.Release();
        }
    }

    /// <summary>
    /// Handles one message with a token not tied to the host's stop, so a handler that started
    /// finishes: success deletes it, a never-retry failure moves it aside, a retryable one shortens
    /// its visibility.
    /// </summary>
    private async Task ProcessAsync(Message message)
    {
        var body = message.Body ?? string.Empty;
        var read = _dispatcher.Read(body);
        if (read.Message is not { } @event)
        {
            NotificationLog.EventRejected(_logger, read.DetailType, read.CorrelationId, read.Problem!);
            try
            {
                await _deadLetters.SendAsync(body, read.Problem!, CancellationToken.None);
                await DeleteAsync(message);
            }
            catch (Exception ex)
            {
                // Left on the queue: the next receive rejects it again, or redrive moves it aside.
                NotificationLog.DeadLetterSendFailed(_logger, null, ErrorKindOf(ex));
            }

            return;
        }

        using var activity = NotificationTelemetry.StartConsumer(@event);
        var started = Stopwatch.GetTimestamp();
        ProcessingOutcome outcome;
        try
        {
            await using (new VisibilityHeartbeat(_client, _options.Url!, message.ReceiptHandle, _options.HeartbeatInterval, _options.Visibility))
            {
                outcome = await _dispatcher.HandleAsync(@event, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            var receiveCount = ReceiveCountOf(message);
            var retryIn = RetryBackoff.SecondsFor(receiveCount);
            var kind = FailureKindOf(ex);
            activity?.SetStatus(ActivityStatusCode.Error, kind);
            await RetryLaterAsync(message, retryIn);
            NotificationLog.EventProcessingFailed(_logger, @event.EventId, @event.DetailType, @event.CorrelationId, receiveCount, retryIn, kind);
            return;
        }

        await DeleteAsync(message);
        NotificationLog.EventProcessed(
            _logger,
            @event.EventId,
            @event.DetailType,
            @event.CorrelationId,
            outcome.ToString().ToLowerInvariant(),
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }

    /// <summary>Deletes a handled message. A failed delete leaves it to reappear, which handlers tolerate.</summary>
    private async Task DeleteAsync(Message message)
    {
        try
        {
            await _client.DeleteMessageAsync(new DeleteMessageRequest { QueueUrl = _options.Url, ReceiptHandle = message.ReceiptHandle });
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException or OperationCanceledException)
        {
            // The message reappears after its visibility timeout and is handled again, idempotently.
        }
    }

    /// <summary>Makes a failed message visible again after the backoff. If that fails, the full timeout applies.</summary>
    private async Task RetryLaterAsync(Message message, int seconds)
    {
        try
        {
            await _client.ChangeMessageVisibilityAsync(
                new ChangeMessageVisibilityRequest { QueueUrl = _options.Url, ReceiptHandle = message.ReceiptHandle, VisibilityTimeout = seconds });
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException or OperationCanceledException)
        {
            // The message reappears after the full visibility timeout instead.
        }
    }

    /// <summary>The message's <c>ApproximateReceiveCount</c>, or 1.</summary>
    private static int ReceiveCountOf(Message message) =>
        message.Attributes is { } attributes
        && attributes.TryGetValue("ApproximateReceiveCount", out var text)
        && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count)
            ? count
            : 1;

    /// <summary>The <c>errorKind</c> of a handler failure (data-model.md section 13).</summary>
    private static string FailureKindOf(Exception ex) => ex switch
    {
        RetryableFailure failure => failure.ErrorKind,
        SinkFailedException => RetryableFailure.SinkFailed,
        DynamoStoreUnavailableException => RetryableFailure.StoreUnavailable,
        _ => RetryableFailure.Unexpected,
    };

    /// <summary>The <c>errorKind</c> of a queue failure.</summary>
    private static string ErrorKindOf(Exception ex) => ex switch
    {
        OperationCanceledException => "timeout",
        AmazonServiceException service when service.ErrorCode is { Length: > 0 } code => code,
        AmazonClientException or HttpRequestException => "unreachable",
        _ => "error",
    };

    #endregion
}
