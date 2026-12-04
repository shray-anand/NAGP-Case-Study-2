using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;
using TeamPulse.Challenges.Domain.Enrollments.Events;

namespace TeamPulse.Challenges.Domain.Enrollments;

/// <summary>
/// One member's participation in one challenge (data-model.md section 2, research R2). A separate
/// aggregate from <see cref="Challenge"/>, so two members joining at once don't conflict. Joining is
/// allowed up to the challenge's last day to join, judged on the member's <c>today</c> (FR-005,
/// clarification Q3), and raises <see cref="MemberJoined"/> (FR-006). Members can't leave (FR-007), so
/// nothing changes after creation.
/// </summary>
public sealed class Enrollment : AggregateRoot
{
    #region Constants and fields

    /// <summary>The <c>409</c> detail when the target can't be reached any more (data-model.md section 2).</summary>
    public const string JoinClosedDetail = "The target can no longer be reached in the days left.";

    #endregion

    #region Constructors

    /// <summary>For EF Core materialisation only.</summary>
    private Enrollment()
    {
    }

    /// <summary>Creates a new enrollment.</summary>
    private Enrollment(Guid challengeId, Guid userId, Guid teamId, DateOnly joinedOn, DateTimeOffset now)
    {
        Id = Guid.CreateVersion7(now);
        ChallengeId = challengeId;
        UserId = userId;
        TeamId = teamId;
        JoinedOn = joinedOn;
        JoinedAt = now;
    }

    #endregion

    #region Properties

    /// <summary>The enrollment's ID: a UUID v7.</summary>
    public Guid Id { get; private set; }

    /// <summary>The challenge joined.</summary>
    public Guid ChallengeId { get; private set; }

    /// <summary>The member's token <c>sub</c>. Never returned to anyone but that member, and then only as "joined".</summary>
    public Guid UserId { get; private set; }

    /// <summary>The member's token <c>team_id</c> when joining. A member's team never changes (slice 3).</summary>
    public Guid TeamId { get; private set; }

    /// <summary>The member's calendar day when they joined. Days before it don't count (FR-008).</summary>
    public DateOnly JoinedOn { get; private set; }

    /// <summary>When the member joined.</summary>
    public DateTimeOffset JoinedAt { get; private set; }

    #endregion

    #region Public methods

    /// <summary>
    /// Joins <paramref name="challenge"/> as a member of the caller's team and raises
    /// <see cref="MemberJoined"/> (FR-005, FR-006). A repeat join is decided before this, by the caller.
    /// </summary>
    /// <param name="challenge">The challenge.</param>
    /// <param name="userId">The member's token <c>sub</c>.</param>
    /// <param name="teamId">The member's token <c>team_id</c>.</param>
    /// <param name="today">The member's validated calendar day, stored as <see cref="JoinedOn"/>.</param>
    /// <param name="now">The time of joining.</param>
    /// <returns>The new enrollment.</returns>
    /// <exception cref="DomainException">
    /// <see cref="DomainRule.JoinClosed"/> after the challenge's last day to join, which includes every
    /// ended challenge.
    /// </exception>
    public static Enrollment Join(Challenge challenge, Guid userId, Guid teamId, DateOnly today, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        if (!challenge.AllowsJoiningOn(today))
        {
            throw new DomainException(DomainRule.JoinClosed, JoinClosedDetail);
        }

        var enrollment = new Enrollment(challenge.Id, userId, teamId, today, now);
        enrollment.Raise(new MemberJoined(
            enrollment.Id,
            challenge.Id,
            userId,
            teamId,
            challenge.ActivityType,
            challenge.StartDate,
            challenge.EndDate,
            challenge.Target,
            today));
        return enrollment;
    }

    #endregion
}
