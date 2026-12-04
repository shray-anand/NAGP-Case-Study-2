using System.Globalization;

namespace TeamPulse.Notification.Delivery;

/// <summary>
/// Each notification's identity, its <c>notificationId</c> (data-model.md section 8
/// <c>NotificationEntry.notificationId</c>, research R7, D29). The same cause always gives the same
/// identity, so redelivered, republished and repeated events can't write a second entry.
/// </summary>
public static class NotificationIds
{
    #region Public methods

    /// <summary><c>reminder:&lt;userId&gt;:&lt;date&gt;</c>: one reminder per member and day.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="day">The day the reminder is about.</param>
    /// <returns>The identity.</returns>
    public static string Reminder(Guid userId, DateOnly day) =>
        $"{NotificationKind.Reminder}:{Id(userId)}:{Date(day)}";

    /// <summary><c>streak-milestone:&lt;habitId&gt;:&lt;milestone&gt;</c>: one message per habit and milestone.</summary>
    /// <param name="habitId">The habit.</param>
    /// <param name="milestone">The milestone, in days.</param>
    /// <returns>The identity.</returns>
    public static string StreakMilestone(Guid habitId, int milestone) =>
        string.Create(CultureInfo.InvariantCulture, $"{NotificationKind.StreakMilestone}:{Id(habitId)}:{milestone}");

    /// <summary><c>badge-awarded:&lt;userId&gt;:&lt;badgeId&gt;</c>: one message per member and badge.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="badgeId">The badge's slug.</param>
    /// <returns>The identity.</returns>
    public static string BadgeAwarded(Guid userId, string badgeId) =>
        $"{NotificationKind.BadgeAwarded}:{Id(userId)}:{badgeId}";

    /// <summary><c>challenge-joined:&lt;userId&gt;:&lt;challengeId&gt;</c>: one confirmation per member and challenge.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <returns>The identity.</returns>
    public static string ChallengeJoined(Guid userId, Guid challengeId) =>
        $"{NotificationKind.ChallengeJoined}:{Id(userId)}:{Id(challengeId)}";

    /// <summary><c>team-milestone:&lt;userId&gt;:&lt;challengeId&gt;:&lt;milestone&gt;</c>: one message per participant, challenge and milestone.</summary>
    /// <param name="userId">The participant.</param>
    /// <param name="challengeId">The challenge.</param>
    /// <param name="milestone">The milestone, in percent.</param>
    /// <returns>The identity.</returns>
    public static string TeamMilestone(Guid userId, Guid challengeId, int milestone) =>
        string.Create(CultureInfo.InvariantCulture, $"{NotificationKind.TeamMilestone}:{Id(userId)}:{Id(challengeId)}:{milestone}");

    /// <summary>A UUID as lower-case text, as every identifier is written (data-model.md).</summary>
    /// <param name="id">The identifier.</param>
    /// <returns>The text.</returns>
    public static string Id(Guid id) => id.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>A date as <c>YYYY-MM-DD</c>.</summary>
    /// <param name="day">The date.</param>
    /// <returns>The text.</returns>
    public static string Date(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    #endregion
}
