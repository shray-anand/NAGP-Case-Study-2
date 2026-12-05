using TeamPulse.Notification.Delivery;

namespace TeamPulse.Notification.Rules;

/// <summary>
/// Who is reminded on a day, and of what (data-model.md section 7, FR-011, FR-012). Pure: a habit is
/// open when it is active, was created on or before the day, and has no entry, done or missed, for
/// the day. Each member with at least one open habit gets one reminder listing them.
/// </summary>
public static class ReminderPlan
{
    #region Public methods

    /// <summary>The reminders for <paramref name="day"/>, sorted by member, each listing its open habits sorted by habit.</summary>
    /// <param name="day">The run's day.</param>
    /// <param name="habits">Every habit record.</param>
    /// <param name="loggedHabits">The habits with an entry for the day.</param>
    /// <returns>One reminder per member with something open; none for anybody else.</returns>
    public static IReadOnlyList<MemberReminder> For(DateOnly day, IEnumerable<HabitState> habits, IReadOnlySet<Guid> loggedHabits)
    {
        ArgumentNullException.ThrowIfNull(habits);
        ArgumentNullException.ThrowIfNull(loggedHabits);

        // Identifiers sort as their lower-case text, the order a reader of the entry sees.
        return [.. habits
            .Where(h => h.Active && h.CreatedOn is { } created && created <= day && !loggedHabits.Contains(h.HabitId))
            .GroupBy(h => h.UserId)
            .OrderBy(g => NotificationIds.Id(g.Key), StringComparer.Ordinal)
            .Select(g => new MemberReminder(
                g.Key,
                [.. g.OrderBy(h => NotificationIds.Id(h.HabitId), StringComparer.Ordinal).Select(h => new OpenHabit(h.HabitId, h.ActivityType))]))];
    }

    #endregion
}
