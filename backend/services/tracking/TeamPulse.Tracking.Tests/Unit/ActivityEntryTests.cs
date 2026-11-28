using TeamPulse.Tracking.Domain.Entries;
using TeamPulse.Tracking.Domain.Entries.Events;

namespace TeamPulse.Tracking.Tests.Unit;

/// <summary>Every row of the <see cref="ActivityEntry"/> state transition table (data-model.md section 2, research R9).</summary>
public sealed class ActivityEntryTests
{
    #region Constants and fields

    /// <summary>A fixed time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>A fixed day.</summary>
    private static readonly DateOnly Day = new(2026, 11, 28);

    #endregion

    #region Tests

    /// <summary>No entry → done or missed: created with no previous status, raising the event with <c>previousStatus</c> null.</summary>
    /// <param name="status">The logged status.</param>
    [Theory]
    [InlineData("done")]
    [InlineData("missed")]
    public void Log_creates_an_entry_with_no_previous_status(string status)
    {
        var entry = ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ActivityType.Sleep, Day, EntryStatus.Parse(status), Now);

        Assert.Equal(status, entry.Status.Value);
        Assert.Null(entry.PreviousStatus);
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
        var entry = ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ActivityType.Sleep, Day, EntryStatus.Parse(from), Now);
        entry.ClearDomainEvents();

        Assert.True(entry.ChangeStatus(EntryStatus.Parse(to), Now.AddMinutes(5)));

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
        var entry = ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ActivityType.Sleep, Day, EntryStatus.Parse(status), Now);
        entry.ClearDomainEvents();

        Assert.False(entry.ChangeStatus(EntryStatus.Parse(status), Now.AddMinutes(5)));

        Assert.Empty(entry.DomainEvents);
        Assert.Equal(Now, entry.UpdatedAt);
        Assert.Null(entry.PreviousStatus);
    }

    /// <summary>After two changes, <c>previous_status</c> is the status just before the last change.</summary>
    [Fact]
    public void Previous_status_follows_the_last_change()
    {
        var entry = ActivityEntry.Log(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ActivityType.Sleep, Day, EntryStatus.Done, Now);

        entry.ChangeStatus(EntryStatus.Missed, Now);
        entry.ChangeStatus(EntryStatus.Done, Now);

        Assert.Equal(EntryStatus.Done, entry.Status);
        Assert.Equal(EntryStatus.Missed, entry.PreviousStatus);
    }

    #endregion
}
