using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>The tolerant server-side logging window (research R12), with <c>utcToday</c> fixed.</summary>
public sealed class LoggingWindowTests
{
    #region Constants and fields

    /// <summary>The service's UTC date.</summary>
    private static readonly DateOnly UtcToday = new(2026, 11, 28);

    /// <summary>A habit created long ago, so only the today-based limits apply.</summary>
    private static readonly DateTimeOffset OldHabit = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    #endregion

    #region Tests

    /// <summary><c>utcToday + 1</c> and <c>utcToday − 8</c> pass; <c>utcToday + 2</c> and <c>utcToday − 9</c> fail.</summary>
    /// <param name="offset">Days from <c>utcToday</c>.</param>
    /// <param name="allowed">Whether the day is accepted.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, true)]
    [InlineData(-7, true)]
    [InlineData(-8, true)]
    [InlineData(2, false)]
    [InlineData(-9, false)]
    public void Accepts_from_8_days_before_to_1_day_after_the_utc_date(int offset, bool allowed)
    {
        Assert.Equal(allowed, LoggingWindow.Allows(UtcToday.AddDays(offset), OldHabit, UtcToday));
    }

    /// <summary>A day before the UTC date of the habit's creation minus 1 fails; that day itself passes.</summary>
    [Fact]
    public void Refuses_days_before_the_habit_could_have_existed()
    {
        var createdAt = new DateTimeOffset(2026, 11, 25, 10, 0, 0, TimeSpan.Zero);

        Assert.True(LoggingWindow.Allows(new DateOnly(2026, 11, 24), createdAt, UtcToday));
        Assert.False(LoggingWindow.Allows(new DateOnly(2026, 11, 23), createdAt, UtcToday));
    }

    /// <summary>A habit created at 23:59 UTC can be logged for its UTC date minus 1, a local date in a time zone behind UTC.</summary>
    [Fact]
    public void A_habit_created_at_23_59_utc_accepts_the_previous_day()
    {
        var createdAt = new DateTimeOffset(2026, 11, 27, 23, 59, 0, TimeSpan.Zero);

        Assert.True(LoggingWindow.Allows(new DateOnly(2026, 11, 26), createdAt, UtcToday));
        Assert.False(LoggingWindow.Allows(new DateOnly(2026, 11, 25), createdAt, UtcToday));
    }

    #endregion
}
