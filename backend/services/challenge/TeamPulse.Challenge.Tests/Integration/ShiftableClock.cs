using System.Diagnostics;

namespace TeamPulse.Challenges.Tests.Integration;

/// <summary>
/// The service's clock in tests: noon UTC on the day the factory starts, advancing in real time, plus a
/// whole-day shift a test can set, so it can move the service's UTC date to produce ended challenges or
/// a passed last day to join (tasks T012). Tests that shift reset it in a <c>finally</c>.
/// </summary>
public sealed class ShiftableClock : TimeProvider
{
    #region Constants and fields

    /// <summary>When the clock was created, for the real-time part.</summary>
    private readonly long _created = Stopwatch.GetTimestamp();

    /// <summary>The current shift, in days.</summary>
    private int _days;

    #endregion

    #region Properties

    /// <summary>The unshifted start: noon UTC today.</summary>
    public DateTimeOffset Start { get; } = new(DateTime.UtcNow.Date.AddHours(12), TimeSpan.Zero);

    /// <summary>The current shift, in days.</summary>
    public int ShiftedDays => Volatile.Read(ref _days);

    #endregion

    #region Public methods

    /// <summary>The start, plus the real time elapsed, plus the shift.</summary>
    /// <returns>The current time.</returns>
    public override DateTimeOffset GetUtcNow() => Start.AddDays(ShiftedDays) + Stopwatch.GetElapsedTime(_created);

    /// <summary>Moves the clock to <paramref name="days"/> days after the start's date.</summary>
    /// <param name="days">The shift; negative for earlier, 0 to reset.</param>
    public void ShiftDays(int days) => Volatile.Write(ref _days, days);

    #endregion
}
