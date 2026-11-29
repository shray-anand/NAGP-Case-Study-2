using TeamPulse.Tracking.Domain.Common;
using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Domain.Entries.Events;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>
/// Every row of the <see cref="ActivityEntry"/> state transition table (data-model.md section 2,
/// research R9), and the logging rules the aggregate enforces: owner, active habit, window.
/// </summary>
public sealed class ActivityEntryTests
{
    #region Constants and fields

    /// <summary>A fixed time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A fixed day.</summary>
    private static readonly DateOnly Day = new(2026, 11, 28);

    /// <summary>An active habit the caller owns, created long ago.</summary>
    private static readonly TrackedHabit Habit = new(Guid.NewGuid(), ActivityType.Sleep, IsActive: true, OwnedByCaller: true, Now.AddDays(-30));

    #endregion

    #region Tests

    /// <summary>No entry → done or missed: created with no previous status and Habit's activity type, raising the event with <c>previousStatus</c> null.</summary>
    /// <param name="status">The logged status.</param>
    [Theory]
    [InlineData("done")]
    [InlineData("missed")]
    public void Log_creates_an_entry_with_no_previous_status(string status)
    {
        var entry = NewEntry(EntryStatus.Parse(status));

        Assert.Equal(status, entry.Status.Value);
        Assert.Null(entry.PreviousStatus);
        Assert.Equal(Habit.Id, entry.HabitId);
        Assert.Equal(ActivityType.Sleep, entry.ActivityType);
        Assert.Equal(Now, entry.CreatedAt);
        Assert.Equal(Now, entry.UpdatedAt);
        var changed = Assert.IsType<ActivityEntryChanged>(Assert.Single(entry.DomainEvents));
        Assert.Null(changed.PreviousStatus);
        Assert.Equal(entry.Id, changed.EntryId);
        Assert.Equal(Day, changed.ActivityDate);
    }

    /// <summary>done → missed and missed → done: the old status becomes <c>previous_status</c>, <c>updated_at</c> moves and the event carries it.</summary>
    /// <param name="from">The current status.</param>
    /// <param name="to">The requested status.</param>
    [Theory]
    [InlineData("done", "missed")]
    [InlineData("missed", "done")]
    public void ChangeStatus_records_the_previous_status(string from, string to)
    {
        var entry = NewEntry(EntryStatus.Parse(from));
        entry.ClearDomainEvents();

        Assert.True(entry.ChangeStatus(EntryStatus.Parse(to), Habit, Now.AddMinutes(5)));

        Assert.Equal(to, entry.Status.Value);
        Assert.Equal(from, entry.PreviousStatus!.Value);
        Assert.Equal(Now.AddMinutes(5), entry.UpdatedAt);
        var changed = Assert.IsType<ActivityEntryChanged>(Assert.Single(entry.DomainEvents));
        Assert.Equal(from, changed.PreviousStatus!.Value);
        Assert.Equal(to, changed.Status.Value);
    }

    /// <summary>The same status again is a no-op: returns false, raises nothing and keeps <c>updated_at</c> (FR-016).</summary>
    /// <param name="status">The status.</param>
    [Theory]
    [InlineData("done")]
    [InlineData("missed")]
    public void The_same_status_is_a_no_op(string status)
    {
        var entry = NewEntry(EntryStatus.Parse(status));
        entry.ClearDomainEvents();

        Assert.False(entry.ChangeStatus(EntryStatus.Parse(status), Habit, Now.AddMinutes(5)));

        Assert.Empty(entry.DomainEvents);
        Assert.Equal(Now, entry.UpdatedAt);
        Assert.Null(entry.PreviousStatus);
    }

    /// <summary>After two changes, <c>previous_status</c> is the status just before the last change.</summary>
    [Fact]
    public void Previous_status_follows_the_last_change()
    {
        var entry = NewEntry(EntryStatus.Done);

        entry.ChangeStatus(EntryStatus.Missed, Habit, Now);
        entry.ChangeStatus(EntryStatus.Done, Habit, Now);

        Assert.Equal(EntryStatus.Done, entry.Status);
        Assert.Equal(EntryStatus.Missed, entry.PreviousStatus);
    }

    /// <summary>US2-6: a habit the caller doesn't own can't be logged or changed.</summary>
    [Fact]
    public void Only_the_owner_logs()
    {
        var notMine = Habit with { OwnedByCaller = false };
        var entry = NewEntry(EntryStatus.Done);

        Assert.Equal(DomainRule.NotHabitOwner, Refused(() => ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), notMine, Day, EntryStatus.Done, Now)));
        Assert.Equal(DomainRule.NotHabitOwner, Refused(() => entry.ChangeStatus(EntryStatus.Missed, notMine, Now)));
    }

    /// <summary>US2-5, FR-006: a habit that is no longer active can't be logged, and its days can't be changed, not even to the same status.</summary>
    [Fact]
    public void An_inactive_habit_refuses_logs_and_changes()
    {
        var finished = Habit with { IsActive = false };
        var entry = NewEntry(EntryStatus.Done);

        Assert.Equal(DomainRule.HabitNotActive, Refused(() => ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), finished, Day, EntryStatus.Done, Now)));
        Assert.Equal(DomainRule.HabitNotActive, Refused(() => entry.ChangeStatus(EntryStatus.Done, finished, Now)));
    }

    /// <summary>FR-015: a day outside the window is refused when logging and when changing.</summary>
    [Fact]
    public void A_day_outside_the_window_is_refused()
    {
        var entry = NewEntry(EntryStatus.Done);

        Assert.Equal(DomainRule.OutsideLoggingWindow, Refused(() => ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), Habit, Day.AddDays(2), EntryStatus.Done, Now)));
        Assert.Equal(DomainRule.OutsideLoggingWindow, Refused(() => entry.ChangeStatus(EntryStatus.Missed, Habit, Now.AddDays(10))));
    }

    /// <summary>The rules are checked in the API's order: owner before active before window.</summary>
    [Fact]
    public void Rules_are_checked_owner_first()
    {
        var everythingWrong = Habit with { OwnedByCaller = false, IsActive = false };

        Assert.Equal(DomainRule.NotHabitOwner, Refused(() => ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), everythingWrong, Day.AddDays(5), EntryStatus.Done, Now)));
    }

    /// <summary>An entry can only be changed with its own habit.</summary>
    [Fact]
    public void Another_habit_cannot_change_an_entry()
    {
        var entry = NewEntry(EntryStatus.Done);

        Assert.Equal(DomainRule.InvalidValue, Refused(() => entry.ChangeStatus(EntryStatus.Missed, Habit with { Id = Guid.NewGuid() }, Now)));
    }

    #endregion

    #region Private methods

    /// <summary>A new entry of <see cref="Habit"/> on <see cref="Day"/>.</summary>
    private static ActivityEntry NewEntry(EntryStatus status) =>
        ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), Habit, Day, status, Now);

    /// <summary>The rule a refused change reports.</summary>
    private static DomainRule? Refused(Action change) => Assert.Throws<DomainException>(change).Rule;

    #endregion
}
