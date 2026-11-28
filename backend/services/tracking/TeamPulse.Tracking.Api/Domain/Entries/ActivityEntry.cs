using TeamPulse.Tracking.Domain.Common;
using TeamPulse.Tracking.Domain.Entries.Events;

namespace TeamPulse.Tracking.Domain.Entries;

/// <summary>
/// One day of one habit, logged as done or missed: the aggregate root of Event Tracking (data-model.md
/// section 2, research R9). It enforces:
/// - one owner, team, habit, activity type and day, fixed at creation;
/// - <see cref="PreviousStatus"/> is the status before the last change, never equal to the current one;
/// - logging the status the entry already has changes nothing and raises nothing (FR-016).
/// The database's unique <c>(habit_id, activity_date)</c> index keeps one entry per habit per day.
/// </summary>
public sealed class ActivityEntry
{
    #region Constants and fields

    /// <summary>The domain events raised since the last save.</summary>
    private readonly List<IDomainEvent> _domainEvents = [];

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private ActivityEntry()
    {
        ActivityType = null!;
        Status = null!;
    }

    /// <summary>Creates a new entry with no previous status.</summary>
    private ActivityEntry(Guid ownerId, Guid teamId, Guid habitId, ActivityType activityType, DateOnly activityDate, EntryStatus status, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        OwnerId = ownerId;
        TeamId = teamId;
        HabitId = habitId;
        ActivityType = activityType;
        ActivityDate = activityDate;
        Status = status;
        PreviousStatus = null;
        CreatedAt = now;
        UpdatedAt = now;
    }

    #endregion

    #region Properties

    /// <summary>The entry's ID: a UUID v7, the event's <c>activityId</c>.</summary>
    public Guid Id { get; private set; }

    /// <summary>The owner: the caller's <c>sub</c>, who is also the habit's owner (FR-014).</summary>
    public Guid OwnerId { get; private set; }

    /// <summary>The owner's team (FR-018).</summary>
    public Guid TeamId { get; private set; }

    /// <summary>The habit, confirmed with Habit before the first log (FR-017).</summary>
    public Guid HabitId { get; private set; }

    /// <summary>Habit's answer for the activity type, never the caller's input (FR-017).</summary>
    public ActivityType ActivityType { get; private set; }

    /// <summary>The member's calendar day (research R12).</summary>
    public DateOnly ActivityDate { get; private set; }

    /// <summary>Done or missed.</summary>
    public EntryStatus Status { get; private set; }

    /// <summary>The status before the last change; null until the first change.</summary>
    public EntryStatus? PreviousStatus { get; private set; }

    /// <summary>When the entry was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the status last changed; unchanged by a no-op.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The domain events raised since the last save, in order.</summary>
    public IReadOnlyList<IDomainEvent> DomainEvents => _domainEvents;

    #endregion

    #region Public methods

    /// <summary>Creates the day's entry and raises <see cref="ActivityEntryChanged"/> with no previous status.</summary>
    /// <param name="ownerId">The caller's <c>sub</c>.</param>
    /// <param name="teamId">The caller's <c>team_id</c>.</param>
    /// <param name="habitId">The habit.</param>
    /// <param name="activityType">Habit's answer for the activity type.</param>
    /// <param name="activityDate">The member's calendar day.</param>
    /// <param name="status">Done or missed.</param>
    /// <param name="now">The creation time.</param>
    /// <returns>The new entry.</returns>
    public static ActivityEntry Log(
        Guid ownerId, Guid teamId, Guid habitId, ActivityType activityType, DateOnly activityDate, EntryStatus status, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(activityType);
        ArgumentNullException.ThrowIfNull(status);
        var entry = new ActivityEntry(ownerId, teamId, habitId, activityType, activityDate, status, now);
        entry.Raise();
        return entry;
    }

    /// <summary>
    /// Changes the status: the old one becomes <see cref="PreviousStatus"/> and
    /// <see cref="ActivityEntryChanged"/> is raised. The same status again changes nothing.
    /// </summary>
    /// <param name="status">The new status.</param>
    /// <param name="now">The time of the change.</param>
    /// <returns>True when the status changed; false for the no-op.</returns>
    public bool ChangeStatus(EntryStatus status, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (status == Status)
        {
            return false;
        }

        PreviousStatus = Status;
        Status = status;
        UpdatedAt = now;
        Raise();
        return true;
    }

    /// <summary>Forgets the raised events once the unit of work has recorded them.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    #endregion

    #region Private methods

    /// <summary>Raises <see cref="ActivityEntryChanged"/> for the current state.</summary>
    private void Raise() =>
        _domainEvents.Add(new ActivityEntryChanged(Id, HabitId, OwnerId, TeamId, ActivityType, Status, PreviousStatus, ActivityDate));

    #endregion
}
