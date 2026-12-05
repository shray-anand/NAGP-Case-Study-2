using TeamPulse.Notification.Delivery;

namespace TeamPulse.Notification.Tests.Unit;

/// <summary>Each notification identity has the format of data-model.md section 8 <c>NotificationEntry.notificationId</c>.</summary>
public sealed class NotificationIdsTests
{
    #region Constants and fields

    /// <summary>A member.</summary>
    private static readonly Guid User = Guid.Parse("3F2504E0-4F89-11D3-9A0C-0305E82C3301");

    /// <summary>A habit, a challenge.</summary>
    private static readonly Guid Other = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

    #endregion

    #region Tests

    /// <summary>FR-009: one identity per member and day for reminders, written in lower case.</summary>
    [Fact]
    public void Reminder_identity_is_user_and_day()
    {
        Assert.Equal(
            "reminder:3f2504e0-4f89-11d3-9a0c-0305e82c3301:2026-12-04",
            NotificationIds.Reminder(User, new DateOnly(2026, 12, 4)));
    }

    /// <summary>FR-014: one identity per habit and milestone.</summary>
    [Fact]
    public void Streak_milestone_identity_is_habit_and_milestone() =>
        Assert.Equal("streak-milestone:7c9e6679-7425-40de-944b-e07fc1f90ae7:7", NotificationIds.StreakMilestone(Other, 7));

    /// <summary>FR-015: one identity per member and badge.</summary>
    [Fact]
    public void Badge_identity_is_user_and_badge() =>
        Assert.Equal("badge-awarded:3f2504e0-4f89-11d3-9a0c-0305e82c3301:first-step", NotificationIds.BadgeAwarded(User, "first-step"));

    /// <summary>FR-017: one identity per member and challenge.</summary>
    [Fact]
    public void Challenge_joined_identity_is_user_and_challenge() =>
        Assert.Equal(
            "challenge-joined:3f2504e0-4f89-11d3-9a0c-0305e82c3301:7c9e6679-7425-40de-944b-e07fc1f90ae7",
            NotificationIds.ChallengeJoined(User, Other));

    /// <summary>FR-018: one identity per member, challenge and milestone.</summary>
    [Fact]
    public void Team_milestone_identity_is_user_challenge_and_milestone() =>
        Assert.Equal(
            "team-milestone:3f2504e0-4f89-11d3-9a0c-0305e82c3301:7c9e6679-7425-40de-944b-e07fc1f90ae7:50",
            NotificationIds.TeamMilestone(User, Other, 50));

    #endregion
}
