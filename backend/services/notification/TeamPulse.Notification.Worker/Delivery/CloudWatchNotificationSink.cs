using System.Globalization;
using Amazon.CloudWatchLogs;
using Amazon.CloudWatchLogs.Model;
using Amazon.Runtime;

namespace TeamPulse.Notification.Delivery;

/// <summary>
/// The AWS sink (<c>NotificationLog__Target=cloudwatch</c>, research R9, D27): <c>PutLogEvents</c>
/// to <c>NotificationLog__LogGroupName</c> (<c>/teampulse/notifications</c>, created by the CDK), on
/// a stream this task creates once, <c>notification/&lt;host&gt;/&lt;start time&gt;</c>. The message is
/// the entry's JSON. The worker's operational logs stay on stdout, in the service's own log group.
/// </summary>
public sealed class CloudWatchNotificationSink : INotificationSink, IDisposable
{
    #region Constants and fields

    /// <summary>The CloudWatch Logs client.</summary>
    private readonly IAmazonCloudWatchLogs _client;

    /// <summary>The log group.</summary>
    private readonly string _logGroupName;

    /// <summary>The clock for <c>deliveredAt</c> and the event's timestamp.</summary>
    private readonly TimeProvider _time;

    /// <summary>How long one <c>PutLogEvents</c> may take.</summary>
    private readonly TimeSpan _timeout;

    /// <summary>Makes the stream's creation happen once, before the first write.</summary>
    private readonly SemaphoreSlim _streamGate = new(1, 1);

    /// <summary>Whether the stream exists.</summary>
    private bool _streamCreated;

    #endregion

    #region Constructors

    /// <summary>Creates the sink.</summary>
    /// <param name="client">The CloudWatch Logs client.</param>
    /// <param name="options">The validated settings, with the log group.</param>
    /// <param name="time">The clock.</param>
    /// <param name="streamName">The stream; null for <c>notification/&lt;host&gt;/&lt;start time&gt;</c>.</param>
    public CloudWatchNotificationSink(IAmazonCloudWatchLogs client, NotificationLogOptions options, TimeProvider time, string? streamName = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(time);
        _client = client;
        _logGroupName = options.LogGroupName ?? throw new ArgumentException("A log group is required.", nameof(options));
        _time = time;
        _timeout = TimeSpan.FromMilliseconds(options.FlushTimeoutMs);
        StreamName = streamName ?? string.Create(
            CultureInfo.InvariantCulture,
            $"notification/{Environment.MachineName}/{time.GetUtcNow():yyyy-MM-dd'T'HH-mm-ss'Z'}");
    }

    #endregion

    #region Properties

    /// <summary>The log stream this task writes to.</summary>
    public string StreamName { get; }

    #endregion

    #region Public methods

    /// <inheritdoc />
    public async Task WriteAsync(NotificationEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_timeout);
        try
        {
            await EnsureStreamAsync(timeout.Token);
            var now = _time.GetUtcNow();
            await _client.PutLogEventsAsync(
                new PutLogEventsRequest
                {
                    LogGroupName = _logGroupName,
                    LogStreamName = StreamName,
                    LogEvents = [new InputLogEvent { Message = entry.ToJson(now), Timestamp = now.UtcDateTime }],
                },
                timeout.Token);
        }
        catch (Exception ex) when (ex is AmazonServiceException or AmazonClientException or HttpRequestException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new SinkFailedException("PutLogEvents to the notification log group failed.", ex);
        }
    }

    /// <summary>Disposes the client and the gate.</summary>
    public void Dispose()
    {
        _client.Dispose();
        _streamGate.Dispose();
    }

    #endregion

    #region Private methods

    /// <summary>Creates the stream once; a stream that already exists is fine.</summary>
    private async Task EnsureStreamAsync(CancellationToken cancellationToken)
    {
        if (_streamCreated)
        {
            return;
        }

        await _streamGate.WaitAsync(cancellationToken);
        try
        {
            if (_streamCreated)
            {
                return;
            }

            try
            {
                await _client.CreateLogStreamAsync(
                    new CreateLogStreamRequest { LogGroupName = _logGroupName, LogStreamName = StreamName }, cancellationToken);
            }
            catch (ResourceAlreadyExistsException)
            {
                // Created by an earlier attempt whose answer was lost.
            }

            _streamCreated = true;
        }
        finally
        {
            _streamGate.Release();
        }
    }

    #endregion
}
