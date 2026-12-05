namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// The system clock plus an offset tests can push forward, so a 30-second claim lease (research R7)
/// runs out without waiting for it.
/// </summary>
public sealed class ShiftingClock : TimeProvider
{
    #region Constants and fields

    /// <summary>The offset, in ticks.</summary>
    private long _offsetTicks;

    #endregion

    #region Public methods

    /// <summary>The system's time plus the offset.</summary>
    /// <returns>The current time.</returns>
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));

    /// <summary>Moves the clock forward.</summary>
    /// <param name="by">How far.</param>
    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);

    #endregion
}
