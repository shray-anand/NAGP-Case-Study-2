using TeamPulse.Notification.Rules;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>The milestone rules of data-model.md section 6 (FR-014, FR-018, FR-019).</summary>
public sealed class MilestonesTests
{
    #region Tests

    /// <summary>FR-014: the highest streak threshold at or below the streak, at, below and above each one.</summary>
    /// <param name="streak">The current streak.</param>
    /// <param name="expected">The milestone, or null.</param>
    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, null)]
    [InlineData(2, null)]
    [InlineData(3, 3)]
    [InlineData(6, 3)]
    [InlineData(7, 7)]
    [InlineData(13, 7)]
    [InlineData(14, 14)]
    [InlineData(29, 14)]
    [InlineData(30, 30)]
    [InlineData(59, 30)]
    [InlineData(60, 60)]
    [InlineData(99, 60)]
    [InlineData(100, 100)]
    [InlineData(365, 100)]
    public void Streak_milestone_is_the_highest_threshold_reached(int streak, int? expected) =>
        Assert.Equal(expected, Milestones.ForStreak(streak));

    /// <summary>FR-018: the highest team threshold at or below the progress, for a team of three or more.</summary>
    /// <param name="percent">The team's progress.</param>
    /// <param name="expected">The milestone, or null.</param>
    [Theory]
    [InlineData(0, null)]
    [InlineData(24, null)]
    [InlineData(25, 25)]
    [InlineData(49, 25)]
    [InlineData(50, 50)]
    [InlineData(74, 50)]
    [InlineData(75, 75)]
    [InlineData(99, 75)]
    [InlineData(100, 100)]
    public void Team_milestone_is_the_highest_threshold_reached(int percent, int? expected)
    {
        Assert.Equal(expected, Milestones.ForTeam(percent, 3));
        Assert.Equal(expected, Milestones.ForTeam(percent, 40));
    }

    /// <summary>FR-019: a team below the minimum group size of 3 reaches no milestone, whatever its progress.</summary>
    /// <param name="participants">The team's participants.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Teams_below_three_reach_nothing(int participants)
    {
        Assert.Equal(3, Milestones.MinimumGroupSize);
        foreach (var percent in new[] { 25, 50, 75, 100 })
        {
            Assert.Null(Milestones.ForTeam(percent, participants));
        }
    }

    /// <summary>Data-model.md section 6: the thresholds are exactly the documented lists, ascending.</summary>
    [Fact]
    public void Thresholds_are_the_documented_ones()
    {
        Assert.Equal([3, 7, 14, 30, 60, 100], Milestones.StreakThresholds);
        Assert.Equal([25, 50, 75, 100], Milestones.TeamThresholds);
    }

    #endregion
}
