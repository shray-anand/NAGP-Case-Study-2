using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Tracking.Application.Validation;
using TeamPulse.Tracking.Domain.Entries;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>The Tracking rows of data-model.md section 8. Keys are camelCase, and malformed values are field errors.</summary>
public sealed class TrackingFieldRulesTests
{
    #region Constants and fields

    /// <summary>The service's UTC date.</summary>
    private static readonly DateOnly UtcToday = new(2026, 11, 28);

    #endregion

    #region Tests

    /// <summary>The log body's <c>status</c>: done or missed.</summary>
    /// <param name="value">The raw status.</param>
    /// <param name="valid">Whether it is accepted.</param>
    [Theory]
    [InlineData("done", true)]
    [InlineData("missed", true)]
    [InlineData("Done", false)]
    [InlineData("skipped", false)]
    [InlineData(null, false)]
    public void Status_is_done_or_missed(string? value, bool valid)
    {
        var errors = new FieldErrors();
        TrackingFieldRules.Status(value, errors);

        Assert.Equal(!valid, errors.HasErrors);
        if (!valid)
        {
            Assert.Equal([TrackingFieldRules.StatusMessage], errors.Errors["status"]);
        }
    }

    /// <summary><c>activityDate</c>: exactly <c>YYYY-MM-DD</c> and a real date; the window is tested separately.</summary>
    /// <param name="value">The raw date.</param>
    /// <param name="valid">Whether it is accepted.</param>
    [Theory]
    [InlineData("2026-11-28", true)]
    [InlineData("2028-02-29", true)]
    [InlineData("2026-02-30", false)]
    [InlineData("2026-1-5", false)]
    [InlineData("28-11-2026", false)]
    [InlineData("today", false)]
    public void Activity_date_is_a_real_iso_date(string value, bool valid)
    {
        var errors = new FieldErrors();
        var date = TrackingFieldRules.ActivityDate(value, errors);

        Assert.Equal(valid, date is not null);
        Assert.Equal(!valid, errors.Errors.ContainsKey("activityDate"));
    }

    /// <summary>The list filters take values from their lists, and <c>habitId</c> is a UUID.</summary>
    [Fact]
    public void List_filters_take_values_from_their_lists()
    {
        var errors = new FieldErrors();
        Assert.Null(TrackingFieldRules.StatusFilter("", errors));
        Assert.Equal(EntryStatus.Missed, TrackingFieldRules.StatusFilter("missed", errors));
        Assert.Equal(ActivityType.Sleep, TrackingFieldRules.ActivityTypeFilter("sleep", errors));
        Assert.False(errors.HasErrors);

        TrackingFieldRules.StatusFilter("skipped", errors);
        TrackingFieldRules.ActivityTypeFilter("yoga", errors);
        TrackingFieldRules.HabitIdFilter("not-a-uuid", errors);
        Assert.Equal(["activityType", "habitId", "status"], errors.Errors.Keys.Order());
    }

    /// <summary><c>from</c> and <c>to</c> default to <c>utcToday − 29</c> and <c>utcToday + 1</c>.</summary>
    [Fact]
    public void The_range_defaults_to_the_last_30_days()
    {
        var errors = new FieldErrors();
        var (from, to) = TrackingFieldRules.Range(null, null, UtcToday, errors);

        Assert.False(errors.HasErrors);
        Assert.Equal(UtcToday.AddDays(-29), from);
        Assert.Equal(UtcToday.AddDays(1), to);
    }

    /// <summary><c>to</c> before <c>from</c> fails; <c>to − from</c> of 365 days passes and 366 fails; malformed dates fail.</summary>
    /// <param name="from">The raw <c>from</c>.</param>
    /// <param name="to">The raw <c>to</c>.</param>
    /// <param name="valid">Whether the range is accepted.</param>
    [Theory]
    [InlineData("2026-11-01", "2026-11-28", true)]
    [InlineData("2026-11-28", "2026-11-28", true)]
    [InlineData("2026-11-28", "2026-11-27", false)]
    [InlineData("2025-11-28", "2026-11-28", true)]
    [InlineData("2025-11-27", "2026-11-28", false)]
    [InlineData("2026-13-01", "2026-11-28", false)]
    [InlineData("2026-11-01", "soon", false)]
    public void The_range_is_ordered_and_at_most_a_year(string from, string to, bool valid)
    {
        var errors = new FieldErrors();
        TrackingFieldRules.Range(from, to, UtcToday, errors);

        Assert.Equal(!valid, errors.HasErrors);
        if (!valid)
        {
            Assert.All(errors.Errors.Values, messages => Assert.Equal([TrackingFieldRules.RangeMessage], messages));
        }
    }

    /// <summary><c>page</c> and <c>pageSize</c>, as slice 3.</summary>
    [Fact]
    public void Paging_is_validated()
    {
        var errors = new FieldErrors();
        var request = TrackingFieldRules.Paging(null, null, errors);
        Assert.Equal((1, 20), (request.Page, request.Size));

        TrackingFieldRules.Paging("0", "101", errors);
        Assert.Equal(["page", "pageSize"], errors.Errors.Keys.Order());
    }

    #endregion
}
