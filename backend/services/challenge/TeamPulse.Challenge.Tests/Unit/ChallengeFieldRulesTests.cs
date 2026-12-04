using System.Text.Json;
using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Challenges.Application.Validation;
using TeamPulse.Challenges.Domain.Challenges;

namespace TeamPulse.Challenges.Tests.Unit;

/// <summary>The field rules of data-model.md section 13 <c>FieldRule</c>, with their exact messages.</summary>
public sealed class ChallengeFieldRulesTests
{
    #region Constants and fields

    /// <summary>The service's UTC date in these tests.</summary>
    private static readonly DateOnly UtcToday = new(2026, 12, 3);

    #endregion

    #region Tests

    /// <summary><c>today</c>: from <c>utcToday − 1</c> to <c>utcToday + 1</c>; anything else, or a malformed value, is refused.</summary>
    /// <param name="value">The raw value.</param>
    /// <param name="valid">Whether it is accepted.</param>
    [Theory]
    [InlineData("2026-12-02", true)]
    [InlineData("2026-12-03", true)]
    [InlineData("2026-12-04", true)]
    [InlineData("2026-12-01", false)]
    [InlineData("2026-12-05", false)]
    [InlineData("2026-12-3", false)]
    [InlineData("2026-02-30", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Today_is_within_a_day_of_the_service_date(string? value, bool valid)
    {
        var errors = new FieldErrors();

        var today = ChallengeFieldRules.Today(value, UtcToday, errors);

        Assert.Equal(valid, today is not null);
        AssertMessage(errors, "today", valid ? null : "Send today's date from your device.");
    }

    /// <summary><c>name</c> and <c>description</c>.</summary>
    [Fact]
    public void Name_and_description_have_their_messages()
    {
        var errors = new FieldErrors();

        Assert.Null(ChallengeFieldRules.Name(" ", errors));
        Assert.Null(ChallengeFieldRules.Description(new string('a', 501), errors));
        Assert.Null(ChallengeFieldRules.Description("   ", new FieldErrors()));

        AssertMessage(errors, "name", "Enter a name of up to 80 characters.");
        AssertMessage(errors, "description", "Keep the description to 500 characters.");
    }

    /// <summary><c>activityType</c> on create (required) and as a list filter (optional).</summary>
    [Fact]
    public void Activity_type_on_create_and_as_a_filter()
    {
        var create = new FieldErrors();
        var filter = new FieldErrors();

        Assert.Equal(ActivityType.Sleep, ChallengeFieldRules.ActivityType("sleep", new FieldErrors()));
        Assert.Null(ChallengeFieldRules.ActivityType(null, create));
        Assert.Null(ChallengeFieldRules.ActivityTypeFilter(null, new FieldErrors()));
        Assert.Null(ChallengeFieldRules.ActivityTypeFilter("walking", filter));

        AssertMessage(create, "activityType", "Choose an activity type.");
        AssertMessage(filter, "activityType", "Choose a valid filter.");
    }

    /// <summary><c>startDate</c>: required, not before <c>today</c>.</summary>
    [Fact]
    public void Start_date_is_required_and_not_in_the_past()
    {
        var past = new FieldErrors();
        var missing = new FieldErrors();

        Assert.Equal(UtcToday, ChallengeFieldRules.StartDate("2026-12-03", UtcToday, new FieldErrors()));
        Assert.Null(ChallengeFieldRules.StartDate("2026-12-02", UtcToday, past));
        Assert.Null(ChallengeFieldRules.StartDate("soon", UtcToday, missing));

        AssertMessage(past, "startDate", "The challenge can't start in the past.");
        AssertMessage(missing, "startDate", "Choose a start date.");
    }

    /// <summary><c>endDate</c>: on or after the start, at most 90 days counting both ends.</summary>
    [Fact]
    public void End_date_is_on_or_after_the_start_and_within_90_days()
    {
        var before = new FieldErrors();
        var tooLong = new FieldErrors();

        Assert.Equal(UtcToday.AddDays(89), ChallengeFieldRules.EndDate("2027-03-02", UtcToday, new FieldErrors()));
        Assert.Null(ChallengeFieldRules.EndDate("2026-12-02", UtcToday, before));
        Assert.Null(ChallengeFieldRules.EndDate("2027-03-03", UtcToday, tooLong));

        AssertMessage(before, "endDate", "End on or after the start date.");
        AssertMessage(tooLong, "endDate", "A challenge can last at most 90 days.");
    }

    /// <summary><c>target</c>: a whole number from 1 to the number of days, with the days in the message.</summary>
    [Fact]
    public void Target_is_one_to_the_number_of_days()
    {
        var end = UtcToday.AddDays(29);

        Assert.Equal(30, ChallengeFieldRules.Target(Json("30"), UtcToday, end, new FieldErrors()));
        Assert.Equal(1, ChallengeFieldRules.Target(Json("1"), UtcToday, end, new FieldErrors()));
        foreach (var raw in new[] { "0", "31", "2.5", "\"5\"", "null" })
        {
            var errors = new FieldErrors();
            Assert.Null(ChallengeFieldRules.Target(Json(raw), UtcToday, end, errors));
            AssertMessage(errors, "target", "Choose a target from 1 to 30 days.");
        }

        var missing = new FieldErrors();
        Assert.Null(ChallengeFieldRules.Target(null, null, null, missing));
        AssertMessage(missing, "target", "Choose a target from 1 to 90 days.");
    }

    /// <summary><c>status</c>: repeatable, every status when absent, unknown values refused.</summary>
    [Fact]
    public void Status_filter_is_repeatable()
    {
        var errors = new FieldErrors();

        Assert.Empty(ChallengeFieldRules.StatusFilter(null, new FieldErrors()));
        Assert.Equal(
            [ChallengeStatus.Upcoming, ChallengeStatus.Active],
            ChallengeFieldRules.StatusFilter(["active", "upcoming", "active"], new FieldErrors()));
        ChallengeFieldRules.StatusFilter(["finished"], errors);

        AssertMessage(errors, "status", "Unknown status.");
    }

    /// <summary><c>from</c> and <c>to</c>: optional dates, <c>to</c> not before <c>from</c>.</summary>
    [Fact]
    public void From_and_to_are_optional_and_ordered()
    {
        var reversed = new FieldErrors();
        var malformed = new FieldErrors();

        Assert.Equal((null, null), ChallengeFieldRules.Range(null, null, new FieldErrors()));
        Assert.Equal((UtcToday, UtcToday), ChallengeFieldRules.Range("2026-12-03", "2026-12-03", new FieldErrors()));
        ChallengeFieldRules.Range("2026-12-03", "2026-12-02", reversed);
        ChallengeFieldRules.Range("yesterday", null, malformed);

        AssertMessage(reversed, "to", "End on or after the start date.");
        AssertMessage(malformed, "from", "Choose a valid date.");
    }

    /// <summary><c>joined</c>: optional boolean.</summary>
    [Fact]
    public void Joined_is_an_optional_boolean()
    {
        var errors = new FieldErrors();

        Assert.True(ChallengeFieldRules.Joined("true", new FieldErrors()));
        Assert.False(ChallengeFieldRules.Joined("false", new FieldErrors()));
        Assert.Null(ChallengeFieldRules.Joined(null, new FieldErrors()));
        Assert.Null(ChallengeFieldRules.Joined("yes", errors));

        Assert.True(errors.HasErrors);
    }

    /// <summary><c>page</c> and <c>pageSize</c>, as slice 3.</summary>
    [Fact]
    public void Paging_is_as_slice_3()
    {
        var errors = new FieldErrors();

        var defaults = ChallengeFieldRules.Paging(null, null, new FieldErrors());
        ChallengeFieldRules.Paging("0", "101", errors);

        Assert.Equal(1, defaults.Page);
        Assert.Equal(20, defaults.Size);
        AssertMessage(errors, "page", "Out of range.");
        AssertMessage(errors, "pageSize", "Out of range.");
    }

    #endregion

    #region Private methods

    /// <summary>A JSON value.</summary>
    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Asserts the single message for <paramref name="field"/>, or none when <paramref name="message"/> is null.</summary>
    private static void AssertMessage(FieldErrors errors, string field, string? message)
    {
        if (message is null)
        {
            Assert.False(errors.Errors.ContainsKey(field));
            return;
        }

        Assert.Equal([message], errors.Errors[field]);
    }

    #endregion
}
