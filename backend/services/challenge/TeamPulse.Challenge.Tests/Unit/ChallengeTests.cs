using TeamPulse.Challenges.Domain.Challenges;
using TeamPulse.Challenges.Domain.Common;

namespace TeamPulse.Challenges.Tests.Unit;

/// <summary>
/// The <see cref="Challenge"/> aggregate (FR-001 to FR-003, FR-005, data-model.md section 1): creation
/// accepts and refuses exactly at each boundary with its rule, the status on each boundary day, the last
/// day to join and the day count, and the delete rule.
/// </summary>
public sealed class ChallengeTests
{
    #region Constants and fields

    /// <summary>The administrator's day in these tests.</summary>
    private static readonly DateOnly Today = new(2026, 12, 3);

    /// <summary>A fixed creation time.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    #endregion

    #region Tests

    /// <summary>A challenge starting today with every field at its limit is created as given.</summary>
    [Fact]
    public void A_valid_challenge_is_created()
    {
        var challenge = Create(Today, Today.AddDays(89), 90);

        Assert.Equal(Today, challenge.StartDate);
        Assert.Equal(Today.AddDays(89), challenge.EndDate);
        Assert.Equal(90, challenge.Target);
        Assert.Equal(90, challenge.DayCount);
        Assert.Equal(7, challenge.Id.Version);
        Assert.Empty(challenge.DomainEvents);
    }

    /// <summary>FR-002: the start may be today, never before.</summary>
    [Fact]
    public void The_start_can_be_today_but_not_yesterday()
    {
        Assert.Equal(Today, Create(Today, Today, 1).StartDate);
        AssertRefused(DomainRule.StartsInPast, () => Create(Today.AddDays(-1), Today, 1));
    }

    /// <summary>FR-002: the end may equal the start, never before.</summary>
    [Fact]
    public void The_end_can_equal_the_start_but_not_precede_it()
    {
        Assert.Equal(1, Create(Today.AddDays(3), Today.AddDays(3), 1).DayCount);
        AssertRefused(DomainRule.EndsBeforeStart, () => Create(Today.AddDays(3), Today.AddDays(2), 1));
    }

    /// <summary>FR-002: at most 90 days counting both ends.</summary>
    [Fact]
    public void Ninety_days_are_allowed_and_ninety_one_are_not()
    {
        Assert.Equal(90, Create(Today, Today.AddDays(89), 1).DayCount);
        AssertRefused(DomainRule.TooLong, () => Create(Today, Today.AddDays(90), 1));
    }

    /// <summary>FR-002: the target is from 1 to the number of days.</summary>
    [Fact]
    public void The_target_is_from_one_to_the_number_of_days()
    {
        Assert.Equal(1, Create(Today, Today.AddDays(29), 1).Target);
        Assert.Equal(30, Create(Today, Today.AddDays(29), 30).Target);
        AssertRefused(DomainRule.TargetOutOfRange, () => Create(Today, Today.AddDays(29), 0));
        AssertRefused(DomainRule.TargetOutOfRange, () => Create(Today, Today.AddDays(29), 31));
    }

    /// <summary>The name and description are value objects: trimmed, 1 to 80 and up to 500 characters, empty description means none.</summary>
    [Fact]
    public void The_name_and_description_follow_their_value_rules()
    {
        Assert.True(ChallengeName.TryCreate("  January Move  ", out var name));
        Assert.Equal("January Move", name!.Value);
        Assert.True(ChallengeName.TryCreate(new string('a', 80), out _));
        Assert.False(ChallengeName.TryCreate(new string('a', 81), out _));
        Assert.False(ChallengeName.TryCreate("   ", out _));
        Assert.True(ChallengeDescription.TryCreate("   ", out var none));
        Assert.Null(none);
        Assert.True(ChallengeDescription.TryCreate(new string('a', 500), out _));
        Assert.False(ChallengeDescription.TryCreate(new string('a', 501), out _));
        Assert.Throws<DomainException>(() => ChallengeName.Create(" "));
    }

    /// <summary>FR-003: upcoming the day before the start, active from the start to the end, ended the day after.</summary>
    [Fact]
    public void The_status_follows_the_calendar()
    {
        var challenge = Create(Today.AddDays(2), Today.AddDays(11), 3);

        Assert.Equal(ChallengeStatus.Upcoming, challenge.StatusOn(Today.AddDays(1)));
        Assert.Equal(ChallengeStatus.Active, challenge.StatusOn(Today.AddDays(2)));
        Assert.Equal(ChallengeStatus.Active, challenge.StatusOn(Today.AddDays(11)));
        Assert.Equal(ChallengeStatus.Ended, challenge.StatusOn(Today.AddDays(12)));
    }

    /// <summary>FR-005: the last day to join is the end minus the target plus one, for target 1 and target = days.</summary>
    [Fact]
    public void The_last_day_to_join_is_the_end_minus_the_target_plus_one()
    {
        var targetOne = Create(Today, Today.AddDays(29), 1);
        var targetAll = Create(Today, Today.AddDays(29), 30);
        var targetTwo = Create(Today, Today.AddDays(29), 2);

        Assert.Equal(Today.AddDays(29), targetOne.LastDayToJoin);
        Assert.Equal(Today, targetAll.LastDayToJoin);
        Assert.Equal(Today.AddDays(28), targetTwo.LastDayToJoin);
        Assert.True(targetTwo.AllowsJoiningOn(Today.AddDays(28)));
        Assert.False(targetTwo.AllowsJoiningOn(Today.AddDays(29)));
    }

    /// <summary>FR-003, clarification Q4: a challenge with participants can't be deleted; one without can.</summary>
    [Fact]
    public void A_challenge_with_participants_is_not_deletable()
    {
        var challenge = Create(Today, Today.AddDays(9), 2);

        challenge.EnsureDeletable(hasParticipants: false);
        var refused = Assert.Throws<DomainException>(() => challenge.EnsureDeletable(hasParticipants: true));

        Assert.Equal(DomainRule.HasParticipants, refused.Rule);
        Assert.Equal("People have joined this challenge, so it can't be deleted.", refused.Message);
    }

    /// <summary>FR-032: the name and description never print their text by accident.</summary>
    [Fact]
    public void The_name_and_description_hide_their_text()
    {
        Assert.Equal(nameof(ChallengeName), ChallengeName.Create("Secret plan").ToString());
        Assert.Equal(nameof(ChallengeDescription), ChallengeDescription.Create("Secret details")!.ToString());
    }

    #endregion

    #region Private methods

    /// <summary>An exercise challenge with the given dates and target, created on <see cref="Today"/>.</summary>
    private static Challenge Create(DateOnly start, DateOnly end, int target) =>
        Challenge.Create(ChallengeName.Create("January Move"), null, ActivityType.Exercise, start, end, target, Guid.NewGuid(), Today, Now);

    /// <summary>Asserts that <paramref name="create"/> is refused with <paramref name="rule"/>.</summary>
    private static void AssertRefused(DomainRule rule, Action create)
    {
        var refused = Assert.Throws<DomainException>(create);
        Assert.Equal(rule, refused.Rule);
    }

    #endregion
}
