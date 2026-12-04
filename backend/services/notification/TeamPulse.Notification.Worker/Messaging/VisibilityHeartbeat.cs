using Amazon.SQS;
using Amazon.SQS.Model;

namespace TeamPulse.Notification.Messaging;

/// <summary>
/// Keeps a message invisible while its handler runs (research R3): every
/// <see cref="QueueOptions.HeartbeatInterval"/> it sets the message's visibility to
/// <see cref="QueueOptions.Visibility"/> again, so another poller never receives a message that is
/// still being handled (a reminder run over many members). Dispose it when the handler returns.
/// </summary>
public sealed class VisibilityHeartbeat : IAsyncDisposable
{
    #region Constants and fields

    /// <summary>Stops the loop.</summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>The loop.</summary>
    private readonly Task _loop;

    #endregion

    #region Constructors

    /// <summary>Starts the heartbeat for one received message.</summary>
    /// <param name="client">The SQS client.</param>
    /// <param name="queueUrl">The queue the message came from.</param>
    /// <param name="receiptHandle">The receipt of this receive.</param>
    /// <param name="interval">How often to extend.</param>
    /// <param name="visibility">The visibility each extension sets.</param>
    public VisibilityHeartbeat(IAmazonSQS client, string queueUrl, string receiptHandle, TimeSpan interval, TimeSpan visibility)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrEmpty(queueUrl);
        ArgumentException.ThrowIfNullOrEmpty(receiptHandle);
        _loop = RunAsync(client, queueUrl, receiptHandle, interval, visibility, _stop.Token);
    }

    #endregion

    #region Public methods

    /// <summary>Stops the heartbeat and waits for an extension in progress.</summary>
    /// <returns>A task that completes when the loop has ended.</returns>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _loop;
        _stop.Dispose();
    }

    #endregion

    #region Private methods

    /// <summary>Extends the visibility until stopped. A failed extension is retried at the next tick.</summary>
    private static async Task RunAsync(
        IAmazonSQS client, string queueUrl, string receiptHandle, TimeSpan interval, TimeSpan visibility, CancellationToken stop)
    {
        var seconds = (int)Math.Max(1, Math.Ceiling(visibility.TotalSeconds));
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                try
                {
                    await client.ChangeMessageVisibilityAsync(
                        new ChangeMessageVisibilityRequest { QueueUrl = queueUrl, ReceiptHandle = receiptHandle, VisibilityTimeout = seconds },
                        stop);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The next tick tries again; at worst the message is received twice, which handlers tolerate.
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Stopped.
        }
    }

    #endregion
}
