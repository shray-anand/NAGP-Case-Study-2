using TeamPulse.BuildingBlocks.Application;
using TeamPulse.Habits.Application.Validation;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Tests.Unit;

/// <summary>The Habit rows of data-model.md section 8. Keys are camelCase, and malformed values are field errors.</summary>
public sealed class HabitFieldRulesTests
{
    #region Tests

    /// <summary><c>name</c>: 1 to 80 characters after trimming.</summary>
    [Fact]
    public void Name_is_required_and_at_most_80_characters()
    {
        AssertError(e => HabitFieldRules.Name("", e), "name", HabitFieldRules.NameMessage);
        AssertError(e => HabitFieldRules.Name(new string('x', 81), e), "name", HabitFieldRules.NameMessage);
        AssertValid(e => Assert.Equal("Walk", HabitFieldRules.Name("  Walk ", e)!.Value));
    }

    /// <summary><c>description</c>: optional, up to 500 characters after trimming.</summary>
    [Fact]
    public void Description_is_optional_and_at_most_500_characters()
    {
        AssertError(e => HabitFieldRules.Description(new string('x', 501), e), "description", HabitFieldRules.DescriptionMessage);
        AssertValid(e => Assert.Null(HabitFieldRules.Description("  ", e)));
        AssertValid(e => Assert.Null(HabitFieldRules.Description(null, e)));
    }

    /// <summary><c>activityType</c> on create: required, one of the list.</summary>
    [Fact]
    public void Create_activity_type_is_required_from_the_list()
    {
        AssertError(e => HabitFieldRules.ActivityType(null, e), "activityType", HabitFieldRules.ActivityTypeMessage);
        AssertError(e => HabitFieldRules.ActivityType("yoga", e), "activityType", HabitFieldRules.ActivityTypeMessage);
        AssertValid(e => Assert.Equal(ActivityType.Sleep, HabitFieldRules.ActivityType("sleep", e)));
    }

    /// <summary><c>activityType</c> on edit: absent or equal passes; any other value "can't be changed".</summary>
    [Fact]
    public void Edit_activity_type_must_be_absent_or_unchanged()
    {
        AssertValid(e => HabitFieldRules.UnchangedActivityType(null, ActivityType.Sleep, e));
        AssertValid(e => HabitFieldRules.UnchangedActivityType("sleep", ActivityType.Sleep, e));
        AssertError(e => HabitFieldRules.UnchangedActivityType("exercise", ActivityType.Sleep, e), "activityType", HabitFieldRules.ActivityTypeFixedMessage);
        AssertError(e => HabitFieldRules.UnchangedActivityType("yoga", ActivityType.Sleep, e), "activityType", HabitFieldRules.ActivityTypeFixedMessage);
    }

    /// <summary><c>visibility</c>: absent means private on create; required on edit.</summary>
    [Fact]
    public void Visibility_defaults_on_create_and_is_required_on_edit()
    {
        AssertValid(e => Assert.Equal(Visibility.Private, HabitFieldRules.VisibilityOrPrivate(null, e)));
        AssertError(e => HabitFieldRules.VisibilityOrPrivate("public", e), "visibility", HabitFieldRules.VisibilityMessage);
        AssertError(e => HabitFieldRules.Visibility(null, e), "visibility", HabitFieldRules.VisibilityMessage);
        AssertValid(e => Assert.Equal(Visibility.TeamShared, HabitFieldRules.Visibility("team-shared", e)));
    }

    /// <summary>The status body: completed or archived; active and anything else fail.</summary>
    /// <param name="value">The raw status.</param>
    /// <param name="valid">Whether it is accepted.</param>
    [Theory]
    [InlineData("completed", true)]
    [InlineData("archived", true)]
    [InlineData("active", false)]
    [InlineData("deleted", false)]
    [InlineData(null, false)]
    public void Status_body_is_completed_or_archived(string? value, bool valid)
    {
        var errors = new FieldErrors();
        HabitFieldRules.TargetStatus(value, errors);

        Assert.Equal(!valid, errors.HasErrors);
        if (!valid)
        {
            Assert.Equal([HabitFieldRules.StatusMessage], errors.Errors["status"]);
        }
    }

    /// <summary><c>q</c>: up to 80 characters after trimming; empty is no search.</summary>
    [Fact]
    public void Search_is_at_most_80_characters()
    {
        AssertError(e => HabitFieldRules.Search(new string('x', 81), e), "q", HabitFieldRules.SearchMessage);
        AssertValid(e => Assert.Null(HabitFieldRules.Search("   ", e)));
        AssertValid(e => Assert.Equal("walk", HabitFieldRules.Search(" walk ", e)));
    }

    /// <summary>The list filters: values from their lists; status defaults to active and completed.</summary>
    [Fact]
    public void List_filters_take_values_from_their_lists()
    {
        AssertError(e => HabitFieldRules.ActivityTypeFilter("yoga", e), "activityType", HabitFieldRules.FilterMessage);
        AssertValid(e => Assert.Null(HabitFieldRules.ActivityTypeFilter("", e)));
        AssertError(e => HabitFieldRules.StatusFilter(["active", "deleted"], e), "status", HabitFieldRules.FilterMessage);
        AssertValid(e => Assert.Equal([HabitStatus.Active, HabitStatus.Completed], HabitFieldRules.StatusFilter(null, e)));
        AssertValid(e => Assert.Equal([HabitStatus.Active, HabitStatus.Archived], HabitFieldRules.StatusFilter(["archived", "active", "archived"], e)));
    }

    /// <summary><c>page</c> and <c>pageSize</c>, as slice 3: malformed values are field errors.</summary>
    /// <param name="page">The raw page.</param>
    /// <param name="pageSize">The raw page size.</param>
    /// <param name="field">The failing field, or null.</param>
    [Theory]
    [InlineData(null, null, null)]
    [InlineData("2", "100", null)]
    [InlineData("0", null, "page")]
    [InlineData("abc", null, "page")]
    [InlineData(null, "101", "pageSize")]
    [InlineData(null, "-1", "pageSize")]
    public void Paging_is_validated(string? page, string? pageSize, string? field)
    {
        var errors = new FieldErrors();
        var request = HabitFieldRules.Paging(page, pageSize, errors);

        if (field is null)
        {
            Assert.False(errors.HasErrors);
            Assert.Equal(page is null ? 1 : int.Parse(page, System.Globalization.CultureInfo.InvariantCulture), request.Page);
        }
        else
        {
            Assert.Equal([HabitFieldRules.OutOfRangeMessage], errors.Errors[field]);
        }
    }

    #endregion

    #region Private methods

    /// <summary>Runs a rule and asserts exactly one error on <paramref name="field"/>.</summary>
    private static void AssertError(Action<FieldErrors> rule, string field, string message)
    {
        var errors = new FieldErrors();
        rule(errors);
        Assert.Equal([field], errors.Errors.Keys);
        Assert.Equal([message], errors.Errors[field]);
    }

    /// <summary>Runs a rule and asserts no error.</summary>
    private static void AssertValid(Action<FieldErrors> rule)
    {
        var errors = new FieldErrors();
        rule(errors);
        Assert.False(errors.HasErrors, string.Join("; ", errors.Errors.Keys));
    }

    #endregion
}
