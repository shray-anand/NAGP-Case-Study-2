using TeamPulse.BuildingBlocks.Application;
using TeamPulse.BuildingBlocks.Authentication;
using TeamPulse.Habits.Application;
using TeamPulse.Habits.Domain.Habits;

namespace TeamPulse.Habits.Tests.Unit;

/// <summary>Every row of the access table in data-model.md section 1 (FR-010 to FR-013).</summary>
public sealed class HabitAccessTests
{
    #region Constants and fields

    /// <summary>A fixed time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The owner.</summary>
    private static readonly Guid OwnerId = Guid.NewGuid();

    /// <summary>The owner's team.</summary>
    private static readonly Guid TeamId = Guid.NewGuid();

    #endregion

    #region Properties

    /// <summary>Habits by visibility and status.</summary>
    public static TheoryData<string, string> Habits => new()
    {
        { "private", "active" },
        { "private", "completed" },
        { "private", "archived" },
        { "team-shared", "active" },
        { "team-shared", "completed" },
        { "team-shared", "archived" },
    };

    #endregion

    #region Tests

    /// <summary>The owner has full access in every status.</summary>
    /// <param name="visibility">The habit's visibility.</param>
    /// <param name="status">The habit's status.</param>
    [Theory]
    [MemberData(nameof(Habits))]
    public void The_owner_has_full_access(string visibility, string status)
    {
        var habit = NewHabit(visibility, status);

        var level = HabitAccess.For(habit, new HabitCaller(OwnerId, TeamId));

        Assert.Equal(HabitAccessLevel.Owner, level);
        Assert.Null(HabitAccess.ReadFailure(level));
        Assert.Null(HabitAccess.WriteFailure(level));
    }

    /// <summary>
    /// A teammate reads a shared active or completed habit (200, writes 403), and gets 404 for a private
    /// or archived one.
    /// </summary>
    /// <param name="visibility">The habit's visibility.</param>
    /// <param name="status">The habit's status.</param>
    [Theory]
    [MemberData(nameof(Habits))]
    public void A_teammate_reads_shared_active_or_completed_habits_only(string visibility, string status)
    {
        var habit = NewHabit(visibility, status);
        var readable = visibility == "team-shared" && status != "archived";

        var level = HabitAccess.For(habit, new HabitCaller(Guid.NewGuid(), TeamId));

        Assert.Equal(readable ? HabitAccessLevel.Teammate : HabitAccessLevel.None, level);
        Assert.Equal(readable ? null : FailureKind.NotFound, HabitAccess.ReadFailure(level)?.Kind);
        Assert.Equal(readable ? FailureKind.Forbidden : FailureKind.NotFound, HabitAccess.WriteFailure(level)?.Kind);
    }

    /// <summary>A member of another team gets 404 for every habit.</summary>
    /// <param name="visibility">The habit's visibility.</param>
    /// <param name="status">The habit's status.</param>
    [Theory]
    [MemberData(nameof(Habits))]
    public void Another_team_gets_nothing(string visibility, string status)
    {
        var level = HabitAccess.For(NewHabit(visibility, status), new HabitCaller(Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal(HabitAccessLevel.None, level);
        Assert.Equal(FailureKind.NotFound, HabitAccess.ReadFailure(level)?.Kind);
        Assert.Equal(FailureKind.NotFound, HabitAccess.WriteFailure(level)?.Kind);
    }

    /// <summary>
    /// The role is never consulted: a manager whose managed team is the habit's team but who belongs
    /// elsewhere, and an administrator, get exactly what any member of their own team gets (FR-012).
    /// </summary>
    /// <param name="role">The caller's role.</param>
    [Theory]
    [InlineData("manager")]
    [InlineData("admin")]
    public void Roles_grant_nothing(string role)
    {
        var otherTeam = Guid.NewGuid();
        var caller = new CallerContext(Guid.NewGuid().ToString(), role, otherTeam.ToString(), role == "manager" ? TeamId.ToString() : null);
        Assert.True(HabitCaller.TryFrom(caller, out var habitCaller));

        foreach (var (visibility, status) in new[] { ("team-shared", "active"), ("private", "active") })
        {
            Assert.Equal(HabitAccessLevel.None, HabitAccess.For(NewHabit(visibility, status), habitCaller));
        }
    }

    /// <summary>Claims that aren't UUIDs give no caller, so the request is refused as unauthenticated.</summary>
    [Fact]
    public void Non_uuid_claims_give_no_caller()
    {
        Assert.False(HabitCaller.TryFrom(new CallerContext("user-123", "employee", "team-1", null), out _));
    }

    #endregion

    #region Private methods

    /// <summary>The owner's habit in the given visibility and status.</summary>
    private static Habit NewHabit(string visibility, string status)
    {
        var habit = Habit.Create(OwnerId, TeamId, HabitName.Create("Walk"), null, ActivityType.Exercise, Visibility.Parse(visibility), Now);
        if (status == "completed")
        {
            habit.Complete(DateOnly.FromDateTime(Now.UtcDateTime), Now);
        }
        else if (status == "archived")
        {
            habit.Archive(Now);
        }

        return habit;
    }

    #endregion
}
