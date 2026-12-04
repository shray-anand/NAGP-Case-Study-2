using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Domain.Challenges;

/// <summary>
/// A time-boxed team challenge: the aggregate root of the Challenge service (data-model.md section 1,
/// research R2). It enforces the creation rules against the administrator's <c>today</c> (FR-001,
/// FR-002), derives its status and last day to join from the caller's <c>today</c> (FR-003, FR-005), and
/// refuses deletion once anyone has joined (FR-003, clarification Q4). Nothing changes after creation,
/// so there is no update method and no concurrency token.
/// </summary>
public sealed class Challenge : AggregateRoot
{
    #region Constants and fields

    /// <summary>The <c>409</c> detail when somebody has joined (data-model.md section 18).</summary>
    public const string HasParticipantsDetail = "People have joined this challenge, so it can't be deleted.";

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private Challenge()
    {
        Name = null!;
        ActivityType = null!;
    }

    /// <summary>Creates a new challenge from validated parts.</summary>
    private Challenge(
        ChallengeName name, ChallengeDescription? description, ActivityType activityType, ChallengeWindow window, Guid createdBy, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        Name = name;
        Description = description;
        ActivityType = activityType;
        StartDate = window.StartDate;
        EndDate = window.EndDate;
        Target = window.Target;
        CreatedBy = createdBy;
        CreatedAt = now;
    }

    #endregion

    #region Properties

    /// <summary>The challenge's ID: a UUID v7. Opaque.</summary>
    public Guid Id { get; private set; }

    /// <summary>The name. Never logged or published.</summary>
    public ChallengeName Name { get; private set; }

    /// <summary>The description, or null for none. Never logged or published.</summary>
    public ChallengeDescription? Description { get; private set; }

    /// <summary>The activity type whose done days count.</summary>
    public ActivityType ActivityType { get; private set; }

    /// <summary>The first day.</summary>
    public DateOnly StartDate { get; private set; }

    /// <summary>The last day.</summary>
    public DateOnly EndDate { get; private set; }

    /// <summary>The done days each participant aims for.</summary>
    public int Target { get; private set; }

    /// <summary>The creating administrator's token <c>sub</c>. Never returned.</summary>
    public Guid CreatedBy { get; private set; }

    /// <summary>When the challenge was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The dates and target with their calendar rules.</summary>
    public ChallengeWindow Window => new(StartDate, EndDate, Target);

    /// <summary>The number of days, counting both ends.</summary>
    public int DayCount => Window.DayCount;

    /// <summary>The last day a member can join (FR-005): the end date minus the target plus one.</summary>
    public DateOnly LastDayToJoin => Window.LastDayToJoin;

    #endregion

    #region Public methods

    /// <summary>
    /// Creates a challenge (FR-001, FR-002). The start date must not be before the administrator's
    /// <paramref name="today"/>; the end on or after the start, at most 90 days counting both ends; the
    /// target from 1 to the number of days.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="description">The description, or null for none.</param>
    /// <param name="activityType">The activity type.</param>
    /// <param name="startDate">The first day.</param>
    /// <param name="endDate">The last day.</param>
    /// <param name="target">The done days each participant aims for.</param>
    /// <param name="createdBy">The administrator's token <c>sub</c>.</param>
    /// <param name="today">The administrator's validated calendar day.</param>
    /// <param name="now">The creation time.</param>
    /// <returns>The new challenge.</returns>
    /// <exception cref="DomainException">A date or target rule fails (see <see cref="ChallengeWindow.Create"/>).</exception>
    public static Challenge Create(
        ChallengeName name,
        ChallengeDescription? description,
        ActivityType activityType,
        DateOnly startDate,
        DateOnly endDate,
        int target,
        Guid createdBy,
        DateOnly today,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(activityType);
        var window = ChallengeWindow.Create(startDate, endDate, target, today);
        return new Challenge(name, description, activityType, window, createdBy, now);
    }

    /// <summary>The status on <paramref name="today"/> (FR-003).</summary>
    /// <param name="today">The caller's calendar day.</param>
    /// <returns>Upcoming, active or ended.</returns>
    public ChallengeStatus StatusOn(DateOnly today) => Window.StatusOn(today);

    /// <summary>Whether a member can still join on <paramref name="today"/> (FR-005).</summary>
    /// <param name="today">The member's calendar day.</param>
    /// <returns>True on or before <see cref="LastDayToJoin"/>.</returns>
    public bool AllowsJoiningOn(DateOnly today) => Window.AllowsJoiningOn(today);

    /// <summary>Refuses deleting a challenge somebody has joined (FR-003, clarification Q4).</summary>
    /// <param name="hasParticipants">Whether any enrollment exists.</param>
    /// <exception cref="DomainException"><see cref="DomainRule.HasParticipants"/> when somebody has joined.</exception>
    public void EnsureDeletable(bool hasParticipants)
    {
        if (hasParticipants)
        {
            throw new DomainException(DomainRule.HasParticipants, HasParticipantsDetail);
        }
    }

    #endregion
}
