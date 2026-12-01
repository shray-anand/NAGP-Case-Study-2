using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Tracking.Application.Validation;
using TeamPulse.Tracking.Domain.Streaks;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>
/// The member's <c>today</c> on streak reads (specs/004-event-pipeline-streaks data-model.md section 8
/// <c>FieldRule.today</c>, clarification Q1, FR-020): within one day of the service's UTC date.
/// </summary>
public sealed class StreakDayTests
{
    #region Constants and fields

    /// <summary>The service's UTC date.</summary>
    private static readonly DateOnly UtcToday = new(2026, 11, 30);

    #endregion

    #region Tests

    /// <summary><c>utcToday − 1</c> to <c>utcToday + 1</c> pass; two days off fails.</summary>
    /// <param name="offset">Days from <c>utcToday</c>.</param>
    /// <param name="allowed">Whether the day is accepted.</param>
    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(-2, false)]
    [InlineData(2, false)]
    public void Accepts_one_day_either_side_of_the_utc_date(int offset, bool allowed)
    {
        Assert.Equal(allowed, StreakDay.Allows(UtcToday.AddDays(offset), UtcToday));
    }

    /// <summary>A valid day is returned with no error.</summary>
    [Fact]
    public void The_field_rule_returns_a_valid_day()
    {
        var errors = new FieldErrors();
        Assert.Equal(UtcToday.AddDays(-1), TrackingFieldRules.Today("2026-11-29", UtcToday, errors));
        Assert.False(errors.HasErrors);
    }

    /// <summary>Missing, malformed, impossible and out-of-range values are one <c>today</c> error with the rule's message.</summary>
    /// <param name="value">The raw value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2026-11-3")]
    [InlineData("30/11/2026")]
    [InlineData("2026-02-30")]
    [InlineData("2026-11-27")]
    [InlineData("2026-12-02")]
    public void The_field_rule_refuses_bad_values(string? value)
    {
        var errors = new FieldErrors();
        Assert.Null(TrackingFieldRules.Today(value, UtcToday, errors));
        Assert.True(errors.HasErrors);
        Assert.Equal([StreakDay.Message], errors.Errors["today"]);
    }

    #endregion
}
