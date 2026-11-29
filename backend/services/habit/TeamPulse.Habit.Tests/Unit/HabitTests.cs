using System.Reflection;
using TeamPulse.Habits.Domain.Common;
using TeamPulse.Habits.Domain.Habits;
using TeamPulse.Habits.Domain.Habits.Events;

namespace TeamPulse.Habits.Tests.Unit;

/// <summary>The <see cref="Habit"/> aggregate and its value objects (data-model.md section 1, research R7).</summary>
public sealed class HabitTests
{
    #region Constants and fields

    /// <summary>A fixed time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The fixed time's UTC date.</summary>
    private static readonly DateOnly Today = new(2026, 11, 28);

    #endregion

    #region Tests

    /// <summary>A name is 1 to 80 scalar values after trimming; an emoji counts once (FR-009).</summary>
    /// <param name="raw">The raw name.</param>
    /// <param name="valid">Whether it is accepted.</param>
    [Theory]
    [InlineData("Drink water", true)]
    [InlineData("  Walk  ", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void Names_are_1_to_80_characters_after_trimming(string? raw, bool valid)
    {
        Assert.Equal(valid, HabitName.TryCreate(raw, out var name));
        if (valid)
        {
            Assert.Equal(raw!.Trim(), name!.Value);
        }
    }

    /// <summary>The 80-character limit is inclusive, counted in scalar values.</summary>
    [Fact]
    public void The_name_limit_is_80_scalar_values()
    {
        Assert.True(HabitName.TryCreate(new string('a', 80), out _));
        Assert.False(HabitName.TryCreate(new string('a', 81), out _));
        Assert.True(HabitName.TryCreate(string.Concat(Enumerable.Repeat("💧", 80)), out _));
    }

    /// <summary>A description is optional, up to 500 characters after trimming; empty becomes none.</summary>
    [Fact]
    public void Descriptions_are_optional_and_empty_becomes_none()
    {
        Assert.True(HabitDescription.TryCreate(null, out var none));
        Assert.Null(none);
        Assert.True(HabitDescription.TryCreate("   ", out var blank));
        Assert.Null(blank);
        Assert.True(HabitDescription.TryCreate(" Eight glasses ", out var description));
        Assert.Equal("Eight glasses", description!.Value);
        Assert.True(HabitDescription.TryCreate(new string('a', 500), out _));
        Assert.False(HabitDescription.TryCreate(new string('a', 501), out _));
    }

    /// <summary>The closed lists accept exactly their values, ordinally.</summary>
    [Fact]
    public void Closed_lists_accept_exactly_their_values()
    {
        Assert.Equal(["exercise", "hydration", "sleep", "mindfulness", "nutrition"], ActivityType.All.Select(t => t.Value));
        Assert.Equal(["private", "team-shared"], Visibility.All.Select(v => v.Value));
        Assert.Equal(["active", "completed", "archived"], HabitStatus.All.Select(s => s.Value));
        Assert.False(ActivityType.TryParse("Exercise", out _));
        Assert.False(ActivityType.TryParse("yoga", out _));
        Assert.False(Visibility.TryParse("public", out _));
        Assert.False(HabitStatus.TryParse("deleted", out _));
        Assert.Throws<DomainException>(() => ActivityType.Parse("yoga"));
    }

    /// <summary>Names and descriptions never print their value, so an accidental log line can't leak them (FR-036).</summary>
    [Fact]
    public void Text_values_hide_themselves_from_ToString()
    {
        Assert.DoesNotContain("secret", HabitName.Create("secret walk").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secret", HabitDescription.Create("secret notes")!.ToString(), StringComparison.Ordinal);
    }

    /// <summary><c>Create</c> makes an active habit and raises <see cref="HabitCreated"/> with its IDs and categories.</summary>
    [Fact]
    public void Create_raises_HabitCreated()
    {
        var habit = NewHabit(Visibility.TeamShared);

        Assert.Equal(HabitStatus.Active, habit.Status);
        Assert.Equal(7, habit.Id.Version);
        Assert.Equal(Now, habit.CreatedAt);
        Assert.Equal(Now, habit.UpdatedAt);
        var created = Assert.IsType<HabitCreated>(Assert.Single(habit.DomainEvents));
        Assert.Equal(new HabitCreated(habit.Id, habit.OwnerId, habit.TeamId, ActivityType.Hydration, Visibility.TeamShared), created);
    }

    /// <summary><c>Edit</c> works while active or completed and raises nothing (FR-021).</summary>
    [Fact]
    public void Edit_works_while_active_or_completed_and_raises_nothing()
    {
        var habit = NewHabit();
        habit.ClearDomainEvents();

        habit.Edit(HabitName.Create("Renamed"), null, Visibility.TeamShared, Now.AddMinutes(1));
        Assert.Equal("Renamed", habit.Name.Value);
        Assert.Null(habit.Description);
        Assert.Equal(Visibility.TeamShared, habit.Visibility);
        Assert.Equal(Now.AddMinutes(1), habit.UpdatedAt);

        habit.Complete(Today, Now);
        habit.ClearDomainEvents();
        habit.Edit(HabitName.Create("Again"), HabitDescription.Create("Notes"), Visibility.Private, Now.AddMinutes(2));
        Assert.Empty(habit.DomainEvents);
        Assert.Equal("Again", habit.Name.Value);
    }

    /// <summary><c>Edit</c> on an archived habit throws <c>InvalidTransition</c> (409).</summary>
    [Fact]
    public void Edit_throws_while_archived()
    {
        var habit = NewHabit();
        habit.Archive(Now);

        var error = Assert.Throws<DomainException>(() => habit.Edit(HabitName.Create("x"), null, Visibility.Private, Now));

        Assert.Equal(DomainRule.InvalidTransition, error.Rule);
    }

    /// <summary><c>Archive</c> works from active, sets <c>archived_at</c> and raises <see cref="HabitArchived"/> once.</summary>
    [Fact]
    public void Archive_from_active_raises_HabitArchived_once()
    {
        var habit = NewHabit(Visibility.TeamShared);
        habit.ClearDomainEvents();

        Assert.True(habit.Archive(Now.AddHours(1)));
        Assert.False(habit.Archive(Now.AddHours(2)));

        Assert.Equal(HabitStatus.Archived, habit.Status);
        Assert.Equal(Now.AddHours(1), habit.ArchivedAt);
        var archived = Assert.IsType<HabitArchived>(Assert.Single(habit.DomainEvents));
        Assert.Equal(Visibility.TeamShared, archived.Visibility);
    }

    /// <summary>Active → completed sets <c>completed_on</c> and raises <see cref="HabitCompleted"/>; repeating it is a no-op (US3).</summary>
    [Fact]
    public void Complete_from_active_raises_HabitCompleted_and_repeating_is_a_no_op()
    {
        var habit = NewHabit();
        habit.ClearDomainEvents();

        Assert.True(habit.Complete(Today, Now));
        Assert.False(habit.Complete(Today.AddDays(1), Now.AddDays(1)));

        Assert.Equal(HabitStatus.Completed, habit.Status);
        Assert.Equal(Today, habit.CompletedOn);
        Assert.IsType<HabitCompleted>(Assert.Single(habit.DomainEvents));
    }

    /// <summary>Archived → completed throws <c>InvalidTransition</c>.</summary>
    [Fact]
    public void Complete_throws_while_archived()
    {
        var habit = NewHabit();
        habit.Archive(Now);

        Assert.Equal(DomainRule.InvalidTransition, Assert.Throws<DomainException>(() => habit.Complete(Today, Now)).Rule);
    }

    /// <summary>Completed → archived works and keeps the completion date.</summary>
    [Fact]
    public void Archive_from_completed_keeps_the_completion_date()
    {
        var habit = NewHabit();
        habit.Complete(Today, Now);
        habit.ClearDomainEvents();

        Assert.True(habit.Archive(Now.AddDays(1)));

        Assert.Equal(Today, habit.CompletedOn);
        Assert.IsType<HabitArchived>(Assert.Single(habit.DomainEvents));
    }

    /// <summary>No public member can change the owner, team or activity type after creation (FR-004).</summary>
    [Fact]
    public void Nothing_public_changes_the_fixed_fields()
    {
        var fixedProperties = new[] { nameof(Habit.OwnerId), nameof(Habit.TeamId), nameof(Habit.ActivityType), nameof(Habit.Id) };
        foreach (var name in fixedProperties)
        {
            var property = typeof(Habit).GetProperty(name)!;
            Assert.False(property.SetMethod?.IsPublic ?? false, $"{name} has a public setter");
        }

        var methods = typeof(Habit).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.DoesNotContain(methods, m => m.GetParameters().Any(p => p.ParameterType == typeof(ActivityType)));
    }

    #endregion

    #region Private methods

    /// <summary>A fresh active hydration habit.</summary>
    private static Habit NewHabit(Visibility? visibility = null) =>
        Habit.Create(Guid.NewGuid(), Guid.NewGuid(), HabitName.Create("Drink water"), null, ActivityType.Hydration, visibility ?? Visibility.Private, Now);

    #endregion
}
