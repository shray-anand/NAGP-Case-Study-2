namespace TeamPulse.Notification.Delivery;

/// <summary>
/// The notification kinds, as written in an entry's <c>kind</c> (data-model.md section 8
/// <c>NotificationEntry.kind</c>, <c>notification-entry.schema.json</c>).
/// </summary>
public static class NotificationKind
{
    #region Constants and fields

    /// <summary>A member's habits not yet logged on a day (US1).</summary>
    public const string Reminder = "reminder";

    /// <summary>A habit's streak reached a milestone (US2).</summary>
    public const string StreakMilestone = "streak-milestone";

    /// <summary>A member earned a badge (US2).</summary>
    public const string BadgeAwarded = "badge-awarded";

    /// <summary>A member joined a challenge (US3).</summary>
    public const string ChallengeJoined = "challenge-joined";

    /// <summary>A team of 3 or more reached a progress milestone in a challenge (US3).</summary>
    public const string TeamMilestone = "team-milestone";

    #endregion
}
