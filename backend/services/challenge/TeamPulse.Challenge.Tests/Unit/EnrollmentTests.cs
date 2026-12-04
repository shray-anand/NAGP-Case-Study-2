using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;
using TeamPulse.Challenges.Domain.Enrollments;
using TeamPulse.Challenges.Domain.Enrollments.Events;

namespace TeamPulse.Challenges.Tests.Unit;

/// <summary>
/// <see cref="Enrollment.Join"/> (FR-005, FR-006, data-model.md section 2): allowed for upcoming and active
/// challenges up to the last day to join, refused the day after and for every ended challenge, with the
/// join date and team stored and <see cref="MemberJoined"/> raised with every <c>ChallengeJoined</c> field.
/// </summary>
public sealed class EnrollmentTests
{
    #region Constants and fields

    /// <summary>The day the challenge is created.</summary>
    private static readonly DateOnly Created = new(2026, 12, 3);

    /// <summary>A fixed time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    #endregion

    #region Tests

    /// <summary>Joining an upcoming challenge, and an active one on its last day to join, succeeds.</summary>
    [Fact]
    public void Joining_is_allowed_up_to_the_last_day_to_join()
    {
        var challenge = Challenge(start: Created.AddDays(2), days: 10, target: 3);

        var early = Enrollment.Join(challenge, Guid.NewGuid(), Guid.NewGuid(), Created, Now);
        var last = Enrollment.Join(challenge, Guid.NewGuid(), Guid.NewGuid(), challenge.LastDayToJoin, Now);

        Assert.Equal(ChallengeStatus.Upcoming, challenge.StatusOn(Created));
        Assert.Equal(Created, early.JoinedOn);
        Assert.Equal(challenge.LastDayToJoin, last.JoinedOn);
        Assert.Equal(ChallengeStatus.Active, challenge.StatusOn(last.JoinedOn));
    }

    /// <summary>The day after the last day to join, and after the end, joining is refused with <see cref="DomainRule.JoinClosed"/>.</summary>
    [Fact]
    public void Joining_is_refused_after_the_last_day_to_join()
    {
        var challenge = Challenge(start: Created, days: 10, target: 3);

        foreach (var day in new[] { challenge.LastDayToJoin.AddDays(1), challenge.EndDate, challenge.EndDate.AddDays(1) })
        {
            var refused = Assert.Throws<DomainException>(() => Enrollment.Join(challenge, Guid.NewGuid(), Guid.NewGuid(), day, Now));
            Assert.Equal(DomainRule.JoinClosed, refused.Rule);
            Assert.Equal("The target can no longer be reached in the days left.", refused.Message);
        }
    }

    /// <summary>A target-1 challenge can be joined on its last day, which is also its end.</summary>
    [Fact]
    public void A_target_one_challenge_can_be_joined_on_its_last_day()
    {
        var challenge = Challenge(start: Created, days: 5, target: 1);

        var enrollment = Enrollment.Join(challenge, Guid.NewGuid(), Guid.NewGuid(), challenge.EndDate, Now);

        Assert.Equal(challenge.EndDate, enrollment.JoinedOn);
    }

    /// <summary>The enrollment stores the caller's team and day, and raises <see cref="MemberJoined"/> with every field.</summary>
    [Fact]
    public void Joining_raises_member_joined_with_every_field()
    {
        var challenge = Challenge(start: Created.AddDays(1), days: 30, target: 2);
        var userId = Guid.NewGuid();
        var teamId = Guid.NewGuid();

        var enrollment = Enrollment.Join(challenge, userId, teamId, Created.AddDays(1), Now);

        Assert.Equal(teamId, enrollment.TeamId);
        Assert.Equal(userId, enrollment.UserId);
        Assert.Equal(challenge.Id, enrollment.ChallengeId);
        Assert.Equal(Now, enrollment.JoinedAt);
        var joined = Assert.IsType<MemberJoined>(Assert.Single(enrollment.DomainEvents));
        Assert.Equal(
            new MemberJoined(enrollment.Id, challenge.Id, userId, teamId, ActivityType.Exercise, challenge.StartDate, challenge.EndDate, 2, Created.AddDays(1)),
            joined);
    }

    #endregion

    #region Private methods

    /// <summary>An exercise challenge created on <see cref="Created"/>.</summary>
    private static Challenge Challenge(DateOnly start, int days, int target) =>
        Domain.Challenges.Challenge.Create(
            ChallengeName.Create("January Move"), null, ActivityType.Exercise, start, start.AddDays(days - 1), target, Guid.NewGuid(), Created, Now);

    #endregion
}
