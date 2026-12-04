using TeamPulse.Notification.Rules;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>The open-habit rule of data-model.md section 7 (FR-011, FR-012).</summary>
public sealed class ReminderPlanTests
{
    #region Constants and fields

    /// <summary>The run's day.</summary>
    private static readonly DateOnly Day = new(2026, 12, 4);

    #endregion

    #region Tests

    /// <summary>FR-011: an active habit created on or before the day with no entry is open.</summary>
    [Fact]
    public void An_active_unlogged_habit_created_by_the_day_is_open()
    {
        var user = Guid.NewGuid();
        var today = Habit(user, Day);
        var earlier = Habit(user, Day.AddDays(-30));

        var plan = ReminderPlan.For(Day, [today, earlier], new HashSet<Guid>());

        var reminder = Assert.Single(plan);
        Assert.Equal(user, reminder.UserId);
        Assert.Equal(2, reminder.OpenHabits.Count);
    }

    /// <summary>FR-012: an entry, done or missed, closes a habit for the day; so does being inactive or created later.</summary>
    [Fact]
    public void Logged_inactive_and_later_habits_are_not_open()
    {
        var user = Guid.NewGuid();
        var logged = Habit(user, Day.AddDays(-1));
        var inactive = Habit(user, Day.AddDays(-1)) with { Active = false };
        var later = Habit(user, Day.AddDays(1));
        var tombstone = Habit(user, null) with { Active = false };
        var orphan = Habit(user, null);

        var plan = ReminderPlan.For(Day, [logged, inactive, later, tombstone, orphan], new HashSet<Guid> { logged.HabitId });

        Assert.Empty(plan);
    }

    /// <summary>Data-model.md section 7: one reminder per member, members sorted by ID, habits sorted by ID, members with nothing open left out.</summary>
    [Fact]
    public void Reminders_are_grouped_and_sorted()
    {
        var a = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000000");
        var b = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000000");
        var done = Guid.Parse("cccccccc-0000-0000-0000-000000000000");
        var h1 = Guid.Parse("00000000-0000-0000-0000-00000000000f");
        var h2 = Guid.Parse("0000000a-0000-0000-0000-000000000000");
        var h3 = Guid.Parse("f0000000-0000-0000-0000-000000000000");
        var doneHabit = Guid.NewGuid();
        HabitState[] habits =
        [
            new(b, h3, "sleep", Day, true),
            new(a, h3, "sleep", Day, true),
            new(done, doneHabit, "sleep", Day, true),
            new(a, h1, "exercise", Day, true),
            new(a, h2, "hydration", Day, true),
        ];

        var plan = ReminderPlan.For(Day, habits, new HashSet<Guid> { doneHabit });

        Assert.Equal([a, b], plan.Select(r => r.UserId));
        Assert.Equal([h1, h2, h3], plan[0].OpenHabits.Select(h => h.HabitId));
        Assert.Equal(["exercise", "hydration", "sleep"], plan[0].OpenHabits.Select(h => h.ActivityType));
    }

    /// <summary>Data-model.md section 7: nothing to remind of gives an empty plan.</summary>
    [Fact]
    public void No_habits_give_no_reminders() => Assert.Empty(ReminderPlan.For(Day, [], new HashSet<Guid>()));

    #endregion

    #region Private methods

    /// <summary>An active habit.</summary>
    private static HabitState Habit(Guid user, DateOnly? createdOn) => new(user, Guid.NewGuid(), "hydration", createdOn, true);

    #endregion
}
