using System.Globalization;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Insight.Application.Validation;

namespace TeamPulse.Insight.Tests.Unit;

/// <summary>
/// The field rules of data-model.md section 10 (<c>FieldRule.today</c>, <c>FieldRule.from</c>,
/// <c>FieldRule.to</c>, <c>FieldRule.activityType</c>) at each boundary, against a fixed UTC date (task T009, FR-006).
/// </summary>
public sealed class AnalyticsRangeRulesTests
{
    #region Constants and fields

    /// <summary>The service's UTC date in these tests.</summary>
    private static readonly DateOnly UtcToday = new(2026, 3, 15);

    #endregion

    #region Tests

    /// <summary>Today, yesterday and tomorrow are accepted as the caller's day; two days off and malformed values are not.</summary>
    /// <param name="today">The caller's day.</param>
    /// <param name="valid">Whether it is accepted.</param>
    [Theory]
    [InlineData("2026-03-15", true)]
    [InlineData("2026-03-14", true)]
    [InlineData("2026-03-16", true)]
    [InlineData("2026-03-13", false)]
    [InlineData("2026-03-17", false)]
    [InlineData("2026-3-15", false)]
    [InlineData("2026-02-30", false)]
    [InlineData(null, false)]
    public void Today_is_within_one_day_of_the_service_date(string? today, bool valid)
    {
        var errors = Validate(today, "2026-03-10", "2026-03-14");

        Assert.Equal(valid, !errors.Errors.ContainsKey("today"));
        if (!valid)
        {
            Assert.Equal([AnalyticsRangeRules.TodayMessage], errors.Errors["today"]);
        }
    }

    /// <summary><c>from</c> may be 365 days before today but not 366.</summary>
    [Fact]
    public void From_goes_back_365_days()
    {
        Assert.False(Validate("2026-03-15", Text(UtcToday.AddDays(-365)), Text(UtcToday.AddDays(-365))).HasErrors);
        var errors = Validate("2026-03-15", Text(UtcToday.AddDays(-366)), Text(UtcToday.AddDays(-366)));
        Assert.Equal([AnalyticsRangeRules.TooOldMessage], errors.Errors["from"]);
    }

    /// <summary>A range of 1 day and one of 90 days counting both ends are accepted; 91 days is refused.</summary>
    [Fact]
    public void A_range_is_1_to_90_days()
    {
        Assert.False(Validate("2026-03-15", "2026-03-15", "2026-03-15").HasErrors);
        Assert.False(Validate("2026-03-15", Text(UtcToday.AddDays(-89)), "2026-03-15").HasErrors);
        var errors = Validate("2026-03-15", Text(UtcToday.AddDays(-90)), "2026-03-15");
        Assert.Equal([AnalyticsRangeRules.TooLongMessage], errors.Errors["to"]);
    }

    /// <summary>A range ending tomorrow is refused; one ending on the caller's day ahead of UTC is accepted.</summary>
    [Fact]
    public void A_range_ends_no_later_than_the_callers_today()
    {
        Assert.Equal([AnalyticsRangeRules.FutureMessage], Validate("2026-03-15", "2026-03-10", "2026-03-16").Errors["to"]);
        Assert.False(Validate("2026-03-16", "2026-03-10", "2026-03-16").HasErrors);
    }

    /// <summary><c>to</c> before <c>from</c> is refused.</summary>
    [Fact]
    public void To_is_on_or_after_from()
    {
        Assert.Equal([AnalyticsRangeRules.EndBeforeStartMessage], Validate("2026-03-15", "2026-03-12", "2026-03-11").Errors["to"]);
    }

    /// <summary>Missing or malformed dates get the date message.</summary>
    [Fact]
    public void Missing_dates_are_refused()
    {
        var errors = Validate("2026-03-15", null, "15/03/2026");
        Assert.Equal([AnalyticsRangeRules.DateMessage], errors.Errors["from"]);
        Assert.Equal([AnalyticsRangeRules.DateMessage], errors.Errors["to"]);
    }

    /// <summary>The filter is optional and must be one of the five types.</summary>
    [Fact]
    public void The_activity_type_is_one_of_the_five()
    {
        var errors = new FieldErrors();
        var range = AnalyticsRangeRules.Validate("2026-03-15", "2026-03-10", "2026-03-15", "sleep", UtcToday, errors);
        Assert.Equal("sleep", range?.ActivityType);
        Assert.Null(AnalyticsRangeRules.Validate("2026-03-15", "2026-03-10", "2026-03-15", string.Empty, UtcToday, new FieldErrors())?.ActivityType);
        Assert.Equal([AnalyticsRangeRules.ActivityTypeMessage], Validate("2026-03-15", "2026-03-10", "2026-03-15", "Sleep").Errors["activityType"]);
    }

    /// <summary>Several failures give one message per failing field.</summary>
    [Fact]
    public void Several_failures_give_one_message_per_field()
    {
        var errors = Validate("yesterday", "2026-13-01", "later", "yoga");

        Assert.Equal(["activityType", "from", "to", "today"], errors.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(errors.Errors.Values, messages => Assert.Single(messages));
    }

    /// <summary>A valid request gives the range, its dates and the selected types.</summary>
    [Fact]
    public void A_valid_request_gives_its_dates_and_types()
    {
        var range = AnalyticsRangeRules.Validate("2026-03-15", "2026-03-13", "2026-03-15", null, UtcToday, new FieldErrors());

        Assert.NotNull(range);
        Assert.Equal([new DateOnly(2026, 3, 13), new DateOnly(2026, 3, 14), new DateOnly(2026, 3, 15)], range.Dates);
        Assert.Equal(ActivityTypes.All, range.SelectedTypes);
    }

    #endregion

    #region Private methods

    /// <summary>Runs the rules and returns the errors.</summary>
    private static FieldErrors Validate(string? today, string? from, string? to, string? activityType = null)
    {
        var errors = new FieldErrors();
        AnalyticsRangeRules.Validate(today, from, to, activityType, UtcToday, errors);
        return errors;
    }

    /// <summary>A date as text.</summary>
    private static string Text(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    #endregion
}
