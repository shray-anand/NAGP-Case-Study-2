namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>A clock that always reads the time it was created with.</summary>
/// <param name="now">The time every call returns.</param>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    #region Public methods

    /// <summary>The fixed time.</summary>
    /// <returns>The time given to the constructor.</returns>
    public override DateTimeOffset GetUtcNow() => now;

    #endregion
}
