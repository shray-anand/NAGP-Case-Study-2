using System.Threading.Channels;

namespace TeamPulse.BuildingBlocks.Persistence.Outbox;

/// <summary>
/// Wakes the publisher after a commit that recorded events, so a new event goes out without waiting
/// for the next poll (research R4, SC-004). Pulses coalesce: many commits while the publisher is
/// busy wake it once.
/// </summary>
public sealed class OutboxSignal
{
    #region Constants and fields

    /// <summary>Holds at most one pending pulse; further pulses are dropped until it is taken.</summary>
    private readonly Channel<bool> _pulses = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    #endregion

    #region Public methods

    /// <summary>Signals that new events were committed.</summary>
    public void Pulse() => _pulses.Writer.TryWrite(true);

    /// <summary>Waits for a pulse or for <paramref name="timeout"/>, whichever comes first.</summary>
    /// <param name="timeout">The poll interval.</param>
    /// <param name="cancellationToken">Cancelled when the service stops.</param>
    /// <returns>True when a pulse arrived, false when the wait timed out.</returns>
    public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (_pulses.Reader.TryRead(out _))
        {
            return true;
        }

        using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(timeout);
        try
        {
            await _pulses.Reader.WaitToReadAsync(timer.Token);
            return _pulses.Reader.TryRead(out _);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    #endregion
}
