namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// Team milestones and the minimum group size (spec US3 scenarios 2–6, FR-018 to FR-020, SC-004):
/// no team figure ever goes to a team below 3, and each milestone goes once to each recorded
/// participant and nobody else.
/// </summary>
/// <param name="factory">The worker.</param>
public sealed class GroupSizeTests(NotificationWorkerFactory factory) : IClassFixture<NotificationWorkerFactory>
{
    #region Tests

    /// <summary>
    /// FR-019, SC-004: below 3 participants nothing is written or delivered at any progress, and a
    /// later update with 3 announces only the highest milestone reached.
    /// </summary>
    /// <param name="participants">The team's participants in the early updates.</param>
    /// <returns>A task that completes when the test has run.</returns>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Small_teams_get_nothing_until_they_reach_three(int participants)
    {
        factory.Start();
        var (challenge, team, members) = await JoinAsync(3);

        var early = new List<Guid>();
        foreach (var percent in new[] { 25, 50, 100 })
        {
            early.Add(await factory.SendAsync(TestEvent.ChallengeProgressUpdated(challenge, team, percent, participants)));
        }

        await factory.WaitUntilDrainedAsync();
        Assert.All(members, m => Assert.Empty(factory.Sink.For("team-milestone", m)));
        Assert.Null(await factory.GetItemAsync($"MILESTONE#team#{TestEvent.Id(challenge)}#{TestEvent.Id(team)}", "MILESTONE"));
        Assert.All(early, id => Assert.Equal(["unchanged"], factory.OutcomesOf(id)));

        await factory.SendAllAndDrainAsync(TestEvent.ChallengeProgressUpdated(challenge, team, 60, 3));

        Assert.All(members, m =>
        {
            var entry = Assert.Single(factory.Sink.For("team-milestone", m));
            Assert.Equal($"team-milestone:{TestEvent.Id(m)}:{TestEvent.Id(challenge)}:50", entry.Entry.NotificationId);
            var details = entry.Document.GetProperty("details");
            Assert.Equal(50, details.GetProperty("milestone").GetInt32());
            Assert.Equal(60, details.GetProperty("percentComplete").GetInt32());
            Assert.Equal(3, details.GetProperty("participants").GetInt32());
            Assert.Equal(TestEvent.Id(team), details.GetProperty("teamId").GetString());
        });
    }

    /// <summary>
    /// FR-018, FR-020: at 3 or more, every recorded participant gets each milestone once and nobody
    /// else does; a drop below a milestone and back delivers nothing; no entry names another member.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Each_participant_gets_each_milestone_once()
    {
        factory.Start();
        var (challenge, team, members) = await JoinAsync(4);
        var (_, otherTeam, others) = await JoinAsync(3, challenge);

        await factory.SendAllAndDrainAsync(
            TestEvent.ChallengeProgressUpdated(challenge, team, 10, 4),
            TestEvent.ChallengeProgressUpdated(challenge, team, 30, 4));
        await factory.SendAllAndDrainAsync(TestEvent.ChallengeProgressUpdated(challenge, team, 80, 4));
        await factory.SendAllAndDrainAsync(
            TestEvent.ChallengeProgressUpdated(challenge, team, 30, 4),
            TestEvent.ChallengeProgressUpdated(challenge, team, 80, 4));

        Assert.All(members, m => Assert.Equal(
            [25, 75],
            factory.Sink.For("team-milestone", m).Select(e => e.Document.GetProperty("details").GetProperty("milestone").GetInt32()).Order()));
        Assert.All(others, m => Assert.Empty(factory.Sink.For("team-milestone", m)));
        Assert.NotEqual(team, otherTeam);

        foreach (var entry in factory.Sink.Entries.Where(e => e.Entry.Kind == "team-milestone" && members.Contains(e.Entry.UserId)))
        {
            foreach (var other in members.Concat(others).Where(m => m != entry.Entry.UserId))
            {
                Assert.DoesNotContain(TestEvent.Id(other), entry.Json, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>US3 scenario 6: a participant whose join arrives after an update misses only that announcement.</summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task A_late_joiner_misses_only_the_earlier_announcement()
    {
        factory.Start();
        var (challenge, team, members) = await JoinAsync(3);
        await factory.SendAllAndDrainAsync(TestEvent.ChallengeProgressUpdated(challenge, team, 25, 3));

        var late = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 1);
        await factory.SendAllAndDrainAsync(TestEvent.ChallengeJoined(late, challenge, team, day, day.AddDays(29)));
        await factory.SendAllAndDrainAsync(TestEvent.ChallengeProgressUpdated(challenge, team, 50, 4));

        Assert.All(members, m => Assert.Equal(2, factory.Sink.For("team-milestone", m).Count));
        var lateEntry = Assert.Single(factory.Sink.For("team-milestone", late));
        Assert.Equal(50, lateEntry.Document.GetProperty("details").GetProperty("milestone").GetInt32());
    }

    #endregion

    #region Private methods

    /// <summary>Joins <paramref name="count"/> new members to a new team, in a new challenge unless one is given.</summary>
    private async Task<(Guid Challenge, Guid Team, List<Guid> Members)> JoinAsync(int count, Guid? challengeId = null)
    {
        var challenge = challengeId ?? Guid.NewGuid();
        var team = Guid.NewGuid();
        var members = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();
        var day = new DateOnly(2026, 12, 1);
        await factory.SendAllAndDrainAsync([.. members.Select(m => TestEvent.ChallengeJoined(m, challenge, team, day, day.AddDays(29)))]);
        return (challenge, team, members);
    }

    #endregion
}
