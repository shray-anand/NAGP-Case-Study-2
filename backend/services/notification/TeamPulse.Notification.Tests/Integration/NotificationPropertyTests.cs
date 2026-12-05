using System.Globalization;
using Amazon.SQS.Model;
using TeamPulse.BuildingBlocks.Testing;
using TeamPulse.Notification.Rules;

namespace TeamPulse.Notification.Tests.Integration;

/// <summary>
/// Exactly once, and nothing missed, under redelivery and reordering (SC-003, research R15): seeded
/// random scenarios of members, habits, logs, closes, streak values, badges, joins and standing
/// updates with 1–6 participants. Every event is delivered twice, in a shuffled order, through the
/// queue, then the reminder run runs twice. Joins go first, in their own shuffled phase: a join that
/// arrives after an update misses that update by design (spec US3 scenario 6), which the property
/// would otherwise have to model. <c>NOTIFICATION_PROPERTY_SEED</c> reruns one scenario, and every
/// failure names its seed.
/// </summary>
/// <param name="dynamo">The assembly's DynamoDB Local container.</param>
/// <param name="queues">The assembly's ElasticMQ container.</param>
public sealed class NotificationPropertyTests(DynamoDbContainerFixture dynamo, ElasticMqContainerFixture queues)
{
    #region Constants and fields

    /// <summary>How many scenarios one run checks.</summary>
    private const int ScenarioCount = 100;

    /// <summary>The setting that reruns one seed.</summary>
    private const string SeedVariable = "NOTIFICATION_PROPERTY_SEED";

    /// <summary>How long the queue may take to drain after each phase.</summary>
    private static readonly TimeSpan Drain = TimeSpan.FromMinutes(10);

    /// <summary>The activity types of the habit contract.</summary>
    private static readonly string[] ActivityTypes = ["exercise", "hydration", "sleep", "mindfulness", "nutrition"];

    /// <summary>Badge IDs the scenarios award.</summary>
    private static readonly string[] BadgeIds = ["first-step", "week-streak", "team-player", "early-bird"];

    #endregion

    #region Tests

    /// <summary>
    /// SC-003: no <c>notificationId</c> is written twice; every member's highest streak milestone and
    /// every team's highest milestone reached is announced, and nothing above it; no team message
    /// goes to a team below 3; each badge and join is confirmed once; reminders equal
    /// <see cref="ReminderPlan"/> over the final habits and logs.
    /// </summary>
    /// <returns>A task that completes when the test has run.</returns>
    [Fact]
    public async Task Redelivered_shuffled_events_notify_exactly_once_and_completely()
    {
        var single = Environment.GetEnvironmentVariable(SeedVariable);
        int[] seeds = single is { Length: > 0 }
            ? [int.Parse(single, CultureInfo.InvariantCulture)]
            : [.. Enumerable.Range(Random.Shared.Next(1, int.MaxValue - ScenarioCount), ScenarioCount)];

        await using var factory = await NotificationWorkerFactory.CreateAsync(dynamo, queues, f => f.Settings["Queue:MaxConcurrency"] = "25");
        factory.Start();
        var day = DateOnly.FromDateTime(factory.Clock.GetUtcNow().UtcDateTime);
        var scenarios = seeds.Select(seed => Scenario.Generate(seed, day)).ToList();
        var shuffle = new Random(seeds[0]);

        await SendTwiceShuffledAsync(factory, shuffle, [.. scenarios.SelectMany(s => s.Joins)]);
        await factory.WaitUntilDrainedAsync(Drain);
        await SendTwiceShuffledAsync(factory, shuffle, [.. scenarios.SelectMany(s => s.Events)]);
        await factory.WaitUntilDrainedAsync(Drain);
        for (var run = 0; run < 2; run++)
        {
            await factory.SendAsync(TestEvent.ReminderDue(day), correlationId: $"test-property-run-{run}");
            await factory.WaitUntilDrainedAsync(Drain);
        }

        var entries = factory.Sink.Entries;
        var failures = scenarios
            .SelectMany(s => s.Check(entries, day).Select(problem => $"seed {s.Seed} (rerun with {SeedVariable}={s.Seed}): {problem}"))
            .ToList();
        Assert.True(failures.Count == 0, $"{failures.Count} problems:\n{string.Join('\n', failures.Take(40))}");
    }

    #endregion

    #region Private methods

    /// <summary>Sends every planned event twice, with the same envelope, in a shuffled order, ten to a batch.</summary>
    private static async Task SendTwiceShuffledAsync(NotificationWorkerFactory factory, Random random, IReadOnlyList<Planned> planned)
    {
        var bodies = planned
            .SelectMany(p => Enumerable.Repeat(p, 2))
            .Select(p => NotificationWorkerFactory.EventBody(
                p.Event.Source, p.Event.DetailType, p.Event.Data, p.EventId, $"test-property-{p.EventId:N}", occurredAt: p.OccurredAt))
            .ToArray();
        random.Shuffle(bodies);
        foreach (var batch in bodies.Chunk(10))
        {
            var response = await factory.Queues.Client.SendMessageBatchAsync(
                new SendMessageBatchRequest
                {
                    QueueUrl = factory.QueueUrl,
                    Entries = [.. batch.Select((body, i) => new SendMessageBatchRequestEntry($"m{i}", body))],
                },
                TestContext.Current.CancellationToken);
            Assert.Empty(response.Failed ?? []);
        }
    }

    #endregion

    #region Nested types

    /// <summary>One event of a scenario, with its fixed envelope ID and time.</summary>
    /// <param name="Event">The event.</param>
    /// <param name="EventId">The envelope's <c>eventId</c>, the same in both copies.</param>
    /// <param name="OccurredAt">When the change happened; now when null.</param>
    private sealed record Planned(TestEvent Event, Guid EventId, DateTimeOffset? OccurredAt = null);

    /// <summary>A habit of a scenario and what happens to it.</summary>
    /// <param name="UserId">The owner.</param>
    /// <param name="HabitId">The habit.</param>
    /// <param name="ActivityType">Its activity type.</param>
    /// <param name="CreatedOn">The day it was created.</param>
    /// <param name="Closed">Whether it is archived or completed.</param>
    /// <param name="LoggedOnDay">Whether the run's day is logged.</param>
    /// <param name="Streaks">The streak values published for it.</param>
    private sealed record PlannedHabit(Guid UserId, Guid HabitId, string ActivityType, DateOnly CreatedOn, bool Closed, bool LoggedOnDay, int[] Streaks);

    /// <summary>A team of a scenario's challenge.</summary>
    /// <param name="TeamId">The team.</param>
    /// <param name="Participants">Its joined members.</param>
    /// <param name="Percents">The progress of its standing updates, each with every participant counted.</param>
    private sealed record PlannedTeam(Guid TeamId, Guid[] Participants, int[] Percents);

    /// <summary>One seeded scenario: what is sent and what must be delivered.</summary>
    private sealed class Scenario
    {
        /// <summary>The scenario's seed.</summary>
        public required int Seed { get; init; }

        /// <summary>The members who own habits and earn badges.</summary>
        public required Guid[] Members { get; init; }

        /// <summary>The habits.</summary>
        public required PlannedHabit[] Habits { get; init; }

        /// <summary>The badges awarded, by member.</summary>
        public required (Guid UserId, string BadgeId)[] Badges { get; init; }

        /// <summary>The challenge every team takes part in.</summary>
        public required Guid ChallengeId { get; init; }

        /// <summary>The teams.</summary>
        public required PlannedTeam[] Teams { get; init; }

        /// <summary>The joins, sent before everything else.</summary>
        public required Planned[] Joins { get; init; }

        /// <summary>Every other event.</summary>
        public required Planned[] Events { get; init; }

        /// <summary>Generates the scenario for <paramref name="seed"/>, around the run's <paramref name="day"/>.</summary>
        public static Scenario Generate(int seed, DateOnly day)
        {
            var random = new Random(seed);
            var members = Enumerable.Range(0, random.Next(1, 4)).Select(_ => Guid.NewGuid()).ToArray();
            var habits = members
                .SelectMany(user => Enumerable.Range(0, random.Next(0, 3)).Select(_ => new PlannedHabit(
                    user,
                    Guid.NewGuid(),
                    ActivityTypes[random.Next(ActivityTypes.Length)],
                    random.NextDouble() < 0.1 ? day.AddDays(1) : day.AddDays(-random.Next(0, 4)),
                    random.NextDouble() < 0.2,
                    random.NextDouble() < 0.4,
                    random.NextDouble() < 0.5 ? [.. Enumerable.Range(0, random.Next(1, 5)).Select(_ => random.Next(1, 41))] : [])))
                .ToArray();
            var badges = members
                .SelectMany(user => BadgeIds.OrderBy(_ => random.Next()).Take(random.Next(0, 3)).Select(badge => (user, badge)))
                .ToArray();
            var teams = Enumerable.Range(0, random.Next(1, 3))
                .Select(_ => new PlannedTeam(
                    Guid.NewGuid(),
                    [.. Enumerable.Range(0, random.Next(1, 7)).Select(_ => Guid.NewGuid())],
                    [.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => random.Next(0, 101))]))
                .ToArray();
            var challenge = Guid.NewGuid();

            var events = new List<Planned>();
            foreach (var habit in habits)
            {
                events.Add(new Planned(
                    TestEvent.HabitCreated(habit.UserId, habit.HabitId, habit.ActivityType),
                    Guid.NewGuid(),
                    new DateTimeOffset(habit.CreatedOn.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero)));
                if (habit.LoggedOnDay)
                {
                    events.Add(new Planned(TestEvent.ActivityLogged(habit.UserId, habit.HabitId, day, random.Next(2) == 0 ? "done" : "missed"), Guid.NewGuid()));
                }

                if (random.NextDouble() < 0.3)
                {
                    events.Add(new Planned(TestEvent.ActivityLogged(habit.UserId, habit.HabitId, day.AddDays(-1)), Guid.NewGuid()));
                }

                if (habit.Closed)
                {
                    events.Add(new Planned(
                        random.Next(2) == 0
                            ? TestEvent.HabitArchived(habit.UserId, habit.HabitId, habit.ActivityType)
                            : TestEvent.HabitCompleted(habit.UserId, habit.HabitId, habit.ActivityType),
                        Guid.NewGuid()));
                }

                events.AddRange(habit.Streaks.Select(value => new Planned(TestEvent.StreakUpdated(habit.UserId, habit.HabitId, value), Guid.NewGuid())));
            }

            events.AddRange(badges.Select(b => new Planned(TestEvent.BadgeAwarded(b.user, b.badge), Guid.NewGuid())));
            events.AddRange(teams.SelectMany(t => t.Percents.Select(p =>
                new Planned(TestEvent.ChallengeProgressUpdated(challenge, t.TeamId, p, t.Participants.Length), Guid.NewGuid()))));
            var joins = teams
                .SelectMany(t => t.Participants.Select(user =>
                    new Planned(TestEvent.ChallengeJoined(user, challenge, t.TeamId, day, day.AddDays(13)), Guid.NewGuid())))
                .ToArray();

            return new Scenario
            {
                Seed = seed,
                Members = members,
                Habits = habits,
                Badges = badges,
                ChallengeId = challenge,
                Teams = teams,
                Joins = joins,
                Events = [.. events],
            };
        }

        /// <summary>What the delivered entries get wrong for this scenario; empty when nothing.</summary>
        public List<string> Check(IReadOnlyList<RecordedEntry> all, DateOnly day)
        {
            var problems = new List<string>();
            var users = Members.Concat(Teams.SelectMany(t => t.Participants)).ToHashSet();
            var mine = all.Where(e => users.Contains(e.Entry.UserId)).ToList();

            problems.AddRange(mine.GroupBy(e => e.Entry.NotificationId).Where(g => g.Count() > 1).Select(g => $"{g.Key} written {g.Count()} times"));

            // Reminders: ReminderPlan over the final habits and logs.
            var expected = ReminderPlan.For(
                day,
                Habits.Select(h => new HabitState(h.UserId, h.HabitId, h.ActivityType, h.CreatedOn, !h.Closed)),
                Habits.Where(h => h.LoggedOnDay).Select(h => h.HabitId).ToHashSet());
            var reminders = mine.Where(e => e.Entry.Kind == "reminder" && e.Entry.About == day).ToList();
            foreach (var user in Members)
            {
                var want = expected.SingleOrDefault(r => r.UserId == user)?.OpenHabits.Select(h => TestEvent.Id(h.HabitId)).ToList() ?? [];
                var got = reminders.Where(r => r.Entry.UserId == user).ToList();
                if (want.Count == 0 && got.Count > 0)
                {
                    problems.Add($"{TestEvent.Id(user)} has no open habit but was reminded");
                }
                else if (want.Count > 0 && got.Count != 1)
                {
                    problems.Add($"{TestEvent.Id(user)} has {want.Count} open habits and {got.Count} reminders");
                }
                else if (want.Count > 0)
                {
                    var listed = got[0].Document.GetProperty("details").GetProperty("openHabits").EnumerateArray()
                        .Select(h => h.GetProperty("habitId").GetString()!).ToList();
                    if (!listed.SequenceEqual(want))
                    {
                        problems.Add($"{TestEvent.Id(user)}'s reminder lists [{string.Join(',', listed)}], expected [{string.Join(',', want)}]");
                    }
                }
            }

            // Streaks: the highest milestone reached, and nothing above it.
            foreach (var habit in Habits)
            {
                var top = habit.Streaks.Length == 0 ? null : Milestones.ForStreak(habit.Streaks.Max());
                var announced = mine
                    .Where(e => e.Entry.Kind == "streak-milestone" && e.Document.GetProperty("details").GetProperty("habitId").GetString() == TestEvent.Id(habit.HabitId))
                    .Select(MilestoneOf)
                    .ToList();
                Expect(problems, top, announced, $"habit {TestEvent.Id(habit.HabitId)} (streaks {string.Join(',', habit.Streaks)})");
            }

            // Badges and joins: one each.
            foreach (var (user, badge) in Badges)
            {
                var count = mine.Count(e => e.Entry.NotificationId == $"badge-awarded:{TestEvent.Id(user)}:{badge}");
                if (count != 1)
                {
                    problems.Add($"badge {badge} for {TestEvent.Id(user)} delivered {count} times");
                }
            }

            foreach (var user in Teams.SelectMany(t => t.Participants))
            {
                var count = mine.Count(e => e.Entry.Kind == "challenge-joined" && e.Entry.UserId == user);
                if (count != 1)
                {
                    problems.Add($"join of {TestEvent.Id(user)} confirmed {count} times");
                }
            }

            // Teams: the highest milestone reached with at least 3 participants, to each participant.
            foreach (var team in Teams)
            {
                var top = team.Percents.Select(p => Milestones.ForTeam(p, team.Participants.Length)).Max();
                foreach (var user in team.Participants)
                {
                    var entries = mine.Where(e => e.Entry.Kind == "team-milestone" && e.Entry.UserId == user).ToList();
                    if (entries.Any(e => e.Document.GetProperty("details").GetProperty("participants").GetInt32() < Milestones.MinimumGroupSize))
                    {
                        problems.Add($"{TestEvent.Id(user)} got a team message for fewer than {Milestones.MinimumGroupSize}");
                    }

                    Expect(
                        problems,
                        top,
                        [.. entries.Select(MilestoneOf)],
                        $"participant {TestEvent.Id(user)} of a team of {team.Participants.Length} (percents {string.Join(',', team.Percents)})");
                }
            }

            return problems;
        }

        /// <summary>Records a problem unless the milestones announced include <paramref name="top"/> and nothing above it.</summary>
        private static void Expect(List<string> problems, int? top, List<int> announced, string what)
        {
            if (top is null && announced.Count > 0)
            {
                problems.Add($"{what}: no milestone reached, but [{string.Join(',', announced)}] announced");
            }
            else if (top is { } milestone && (!announced.Contains(milestone) || announced.Any(m => m > milestone)))
            {
                problems.Add($"{what}: highest milestone {milestone}, announced [{string.Join(',', announced)}]");
            }
        }

        /// <summary>The <c>milestone</c> of a milestone entry.</summary>
        private static int MilestoneOf(RecordedEntry entry) => entry.Document.GetProperty("details").GetProperty("milestone").GetInt32();
    }

    #endregion
}
