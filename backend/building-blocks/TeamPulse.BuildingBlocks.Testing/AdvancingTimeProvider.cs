using System.Diagnostics;

namespace TeamPulse.BuildingBlocks.Testing;

/// <summary>
/// A clock that starts at a chosen instant and then advances in real time
/// (specs/003-habits-activity-logging research R18). Tests get a fixed "today" (start at noon UTC and
/// no run crosses midnight), while the outbox backoff still expires on its own.
/// </summary>
/// <param name="start">The time the clock reads when it is created.</param>
public sealed class AdvancingTimeProvider(DateTimeOffset start) : TimeProvider
{
    #region Constants and fields

    /// <summary>When the clock was created, on the monotonic timer.</summary>
    private readonly long _created = Stopwatch.GetTimestamp();

    #endregion

    #region Properties

    /// <summary>The time the clock started at.</summary>
    public DateTimeOffset Start { get; } = start;

    #endregion

    #region Public methods

    /// <summary>The start time plus the real time elapsed since the clock was created.</summary>
    /// <returns>The current time on this clock.</returns>
    public override DateTimeOffset GetUtcNow() => Start + Stopwatch.GetElapsedTime(_created);

    #endregion
}
