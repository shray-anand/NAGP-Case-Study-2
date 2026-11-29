namespace TeamPulse.BuildingBlocks;

/// <summary>Clock helpers shared by the services.</summary>
public static class TimeProviderExtensions
{
    #region Public methods

    /// <summary>
    /// The current UTC time cut to whole microseconds. Postgres <c>timestamptz</c> keeps microseconds,
    /// so a time taken this way is returned by a write exactly as a later read returns it
    /// (specs/003-habits-activity-logging research R18).
    /// </summary>
    /// <param name="time">The clock.</param>
    /// <returns>The current time, without the sub-microsecond ticks.</returns>
    public static DateTimeOffset GetUtcNowToMicroseconds(this TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(time);
        var now = time.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    #endregion
}
