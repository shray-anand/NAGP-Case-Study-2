using TeamPulse.Habits.Domain.Common;
using TeamPulse.Habits.Domain.Habits.Events;

namespace TeamPulse.Habits.Domain.Habits;

/// <summary>
/// A wellness habit: the aggregate root of the Habit service (data-model.md section 1, research R7).
/// It enforces:
/// - the status machine: active, then completed or archived; completed, then archived; nothing
///   returns to active, and repeating the current status is a no-op with no event;
/// - edits (name, description, visibility) only while active or completed;
/// - a fixed owner, team and activity type: no member changes them after creation (FR-004).
/// It also owns the access rule (<see cref="AccessFor"/>). Creating, completing and archiving raise
/// domain events; edits raise none (FR-021).
/// </summary>
public sealed class Habit : AggregateRoot
{
    #region Constants and fields

    /// <summary>The most active habits one member can have (FR-008).</summary>
    public const int ActiveLimit = 50;

    /// <summary>The detail of a refused change in the current status.</summary>
    public const string InvalidTransitionDetail = "This habit can't be changed in its current status.";

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private Habit()
    {
        Name = null!;
        ActivityType = null!;
        Visibility = null!;
        Status = null!;
    }

    /// <summary>Creates a new, active habit.</summary>
    private Habit(
        Guid ownerId, Guid teamId, HabitName name, HabitDescription? description, ActivityType activityType, Visibility visibility, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        OwnerId = ownerId;
        TeamId = teamId;
        Name = name;
        Description = description;
        ActivityType = activityType;
        Visibility = visibility;
        Status = HabitStatus.Active;
        CreatedAt = now;
        UpdatedAt = now;
    }

    #endregion

    #region Properties

    /// <summary>The habit's ID: a UUID v7. Opaque.</summary>
    public Guid Id { get; private set; }

    /// <summary>The creator's token <c>sub</c>. Never changes and is never returned (FR-011).</summary>
    public Guid OwnerId { get; private set; }

    /// <summary>The creator's team at creation. A member's team never changes.</summary>
    public Guid TeamId { get; private set; }

    /// <summary>The name.</summary>
    public HabitName Name { get; private set; }

    /// <summary>The description, or null for none.</summary>
    public HabitDescription? Description { get; private set; }

    /// <summary>The activity type. Never changes (FR-004).</summary>
    public ActivityType ActivityType { get; private set; }

    /// <summary>Who can see the habit.</summary>
    public Visibility Visibility { get; private set; }

    /// <summary>The lifecycle status.</summary>
    public HabitStatus Status { get; private set; }

    /// <summary>When the habit was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>When the habit last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The UTC date the habit was completed, or null. Kept when a completed habit is archived.</summary>
    public DateOnly? CompletedOn { get; private set; }

    /// <summary>When the habit was archived, or null.</summary>
    public DateTimeOffset? ArchivedAt { get; private set; }

    #endregion

    #region Public methods

    /// <summary>Creates an active habit and raises <see cref="HabitCreated"/> (FR-001 to FR-003).</summary>
    /// <param name="ownerId">The creator's token <c>sub</c>.</param>
    /// <param name="teamId">The creator's token <c>team_id</c>.</param>
    /// <param name="name">The name.</param>
    /// <param name="description">The description, or null for none.</param>
    /// <param name="activityType">The activity type, fixed from now on.</param>
    /// <param name="visibility">Who can see the habit.</param>
    /// <param name="now">The creation time.</param>
    /// <returns>The new habit.</returns>
    public static Habit Create(
        Guid ownerId, Guid teamId, HabitName name, HabitDescription? description, ActivityType activityType, Visibility visibility, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(activityType);
        ArgumentNullException.ThrowIfNull(visibility);
        var habit = new Habit(ownerId, teamId, name, description, activityType, visibility, now);
        habit.Raise(new HabitCreated(habit.Id, ownerId, teamId, activityType, visibility));
        return habit;
    }

    /// <summary>
    /// What <paramref name="userId"/> of team <paramref name="teamId"/> may do with this habit
    /// (data-model.md section 1 "Access"): the owner everything; a member of the habit's team may read
    /// it while it is team-shared and active or completed; anyone else nothing. The role is never an
    /// input, so managing a team or being an administrator grants nothing (FR-012).
    /// </summary>
    /// <param name="userId">The member's token <c>sub</c>.</param>
    /// <param name="teamId">The member's token <c>team_id</c>.</param>
    /// <returns>The member's access.</returns>
    public HabitAccess AccessFor(Guid userId, Guid teamId)
    {
        if (userId == OwnerId)
        {
            return HabitAccess.Owner;
        }

        var sharedWithTeam = teamId == TeamId
            && Visibility == Visibility.TeamShared
            && (Status == HabitStatus.Active || Status == HabitStatus.Completed);
        return sharedWithTeam ? HabitAccess.Teammate : HabitAccess.None;
    }

    /// <summary>Changes the name, description and visibility (FR-004). Raises nothing (FR-021).</summary>
    /// <param name="name">The new name.</param>
    /// <param name="description">The new description, or null to clear it.</param>
    /// <param name="visibility">The new visibility.</param>
    /// <param name="now">The time of the change.</param>
    /// <exception cref="DomainException">The habit is archived (<see cref="DomainRule.InvalidTransition"/>).</exception>
    public void Edit(HabitName name, HabitDescription? description, Visibility visibility, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(visibility);
        if (Status == HabitStatus.Archived)
        {
            throw new DomainException(DomainRule.InvalidTransition, "An archived habit can't be edited.");
        }

        Name = name;
        Description = description;
        Visibility = visibility;
        UpdatedAt = now;
    }

    /// <summary>
    /// Completes an active habit for good and raises <see cref="HabitCompleted"/> (FR-005). Completing
    /// a completed habit changes nothing.
    /// </summary>
    /// <param name="today">The UTC date, stored as <see cref="CompletedOn"/>.</param>
    /// <param name="now">The time of the change.</param>
    /// <returns>True when the status changed; false for the no-op.</returns>
    /// <exception cref="DomainException">The habit is archived (<see cref="DomainRule.InvalidTransition"/>).</exception>
    public bool Complete(DateOnly today, DateTimeOffset now)
    {
        if (Status == HabitStatus.Completed)
        {
            return false;
        }

        if (Status != HabitStatus.Active)
        {
            throw new DomainException(DomainRule.InvalidTransition, InvalidTransitionDetail);
        }

        Status = HabitStatus.Completed;
        CompletedOn = today;
        UpdatedAt = now;
        Raise(new HabitCompleted(Id, OwnerId, TeamId, ActivityType));
        return true;
    }

    /// <summary>
    /// Archives an active or completed habit and raises <see cref="HabitArchived"/> (FR-006).
    /// Archiving an archived habit changes nothing. A completed habit keeps its completion date.
    /// </summary>
    /// <param name="now">The time of the change, stored as <see cref="ArchivedAt"/>.</param>
    /// <returns>True when the status changed; false for the no-op.</returns>
    public bool Archive(DateTimeOffset now)
    {
        if (Status == HabitStatus.Archived)
        {
            return false;
        }

        Status = HabitStatus.Archived;
        ArchivedAt = now;
        UpdatedAt = now;
        Raise(new HabitArchived(Id, OwnerId, TeamId, ActivityType, Visibility));
        return true;
    }

    #endregion
}
