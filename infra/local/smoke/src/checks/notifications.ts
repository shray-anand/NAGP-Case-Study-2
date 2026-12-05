// Notifications end to end (specs/007-notifications-reminders spec FR-031, quickstart section 3;
// tasks T036). Entries are read from Loki under {teampulse_log_stream="notifications"}, each checked
// against the entry schema.
//
// Reminders (US1): three fresh members of the smoke team create habits through the Habit API. For a
// day two days ahead, some habits are logged on the bus (done and missed; Tracking's window doesn't
// allow a future day), one is archived and one completed through the API, then the schedule runs for
// that day. Exactly the member with open habits is reminded, of exactly those habits; running again
// and republishing the habit events change nothing.
//
// Milestones (US2): a fresh member's first done day earns first-step; two seeded days before it make a
// 3-day streak. One entry each, and republishing the events adds none.
//
// Challenge updates (US3): "Smoke Notifications A" (three new members per run) and "Smoke
// Notifications B" (two) join a new challenge with target 1 and each log a done day. Five join
// confirmations; team milestones for A's members up to 100, each once; none for B, below 3.
//
// Operators (US4): a malformed HabitCreated is set aside in the notification dead-letter queue with
// a message naming the property, while a valid event behind it still gets its entry; entries are
// found under their own label and never in the operational stream; no habit name, challenge name,
// email or token of the run is in Loki, the entries or the dead-letter listing.
import { randomBytes, randomUUID } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual } from '../assert.ts';
import { putEvents, seedActivityLogged } from '../bus-seed.ts';
import { challengeApi, ensureTeam, waitUntil } from '../challenge-client.ts';
import { lokiCount, lokiQuery } from '../loki.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday, type ReceivedEvent } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, claims, ensureSmokeTeam, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import {
  notificationEntries,
  processedCount,
  queueDeadLetters,
  runSchedule,
  waitForEntries,
  waitForProcessed,
  type NotificationEntry,
  type ScheduleRun,
} from '../notifications.ts';
import { addDays } from '../streak-client.ts';

const SCHEDULE = 'reminder-due-daily';
const HABIT_EVENTS = ['HabitCreated', 'HabitArchived', 'HabitCompleted'];
/** The challenge steps' teams, created once and reused by every run. */
const TEAM_OF_THREE = 'Smoke Notifications A';
const TEAM_OF_TWO = 'Smoke Notifications B';

/** Republishes received events on the bus exactly as they were. */
async function republish(events: ReceivedEvent[]): Promise<void> {
  const response = await putEvents(
    events.map((e) => ({ Source: e.source, DetailType: e.detailType, EventBusName: 'teampulse', Detail: JSON.stringify(e.detail) })),
  );
  expectEqual(response.FailedEntryCount, 0, 'republished entries the bus rejected');
}

const milestoneOf = (entry: NotificationEntry): number => entry.details.milestone as number;

register('notifications', async (ctx) => {
  const run = randomBytes(4).toString('hex');
  const correlation = (step: string) => `smoke-notifications-${run}-${step}`;
  const setup = correlation('setup');
  const day = addDays(utcToday(), 2);
  let teamId = '';
  const members: SmokeUser[] = [];
  /** Events the setup put on the bus under `setup`, so the worker's progress can be awaited. */
  let setupEvents = 0;
  /** Habit and challenge names and descriptions this run sent, which must reach no log (SC-005). */
  const sensitive: string[] = [];

  async function createHabit(token: string, activityType: string): Promise<string> {
    const name = `smoke-habit-${randomBytes(6).toString('hex')}`;
    sensitive.push(name);
    const created = await api('POST', HABITS_URL, {
      token,
      body: { name, activityType },
      correlationId: setup,
    });
    expectEqual(created.status, 201, 'create habit status');
    setupEvents++;
    return ((await created.json()) as { id: string }).id;
  }

  async function setStatus(token: string, habitId: string, status: 'archived' | 'completed'): Promise<void> {
    const response = await api('PUT', `${HABITS_URL}/${habitId}/status`, { token, body: { status }, correlationId: setup });
    expectEqual(response.status, 200, `${status} status`);
    setupEvents++;
  }

  async function seed(member: SmokeUser, habitId: string, status: 'done' | 'missed'): Promise<void> {
    await seedActivityLogged({ userId: member.userId, teamId, habitId, activityType: 'hydration', activityDate: day, status, correlationId: setup });
    setupEvents++;
  }

  // --- US1 (T036): the daily reminder ------------------------------------------------------------------
  await ctx.step('three members of the smoke team register', async () => {
    teamId = await ensureSmokeTeam(await signIn(ADMIN_EMAIL, await adminPassword()));
    for (let i = 0; i < 3; i++) {
      members.push(await registerSmokeUser(teamId, 'Smoke Notified'));
    }
    expectEqual(claims(members[0]!.token).team_id, teamId, 'team');
  });
  if (members.length < 3) {
    return;
  }
  const [open, settled, closed] = members as [SmokeUser, SmokeUser, SmokeUser];
  let openHabits: string[] = [];
  let firstRun: ScheduleRun | undefined;

  await ctx.step(`habits are created, logged on the bus for ${day}, archived and completed; the worker takes them all in`, async () => {
    // The member with open habits: one logged done, two open.
    const loggedDone = await createHabit(open.token, 'hydration');
    openHabits = [await createHabit(open.token, 'sleep'), await createHabit(open.token, 'exercise')];
    await seed(open, loggedDone, 'done');
    // Everything logged (done or missed) or archived.
    const settledDone = await createHabit(settled.token, 'hydration');
    const settledMissed = await createHabit(settled.token, 'hydration');
    const settledArchived = await createHabit(settled.token, 'mindfulness');
    await seed(settled, settledDone, 'done');
    await seed(settled, settledMissed, 'missed');
    await setStatus(settled.token, settledArchived, 'archived');
    // Completed, and logged.
    const closedCompleted = await createHabit(closed.token, 'nutrition');
    const closedDone = await createHabit(closed.token, 'hydration');
    await setStatus(closed.token, closedCompleted, 'completed');
    await seed(closed, closedDone, 'done');

    // Generous: a busy local DynamoDB can time a claim out after writing it, and its lease is 30 s.
    await waitForProcessed(setup, setupEvents, 60_000);
  });

  await ctx.step('the schedule runs for that day: one reminder, for the member with open habits, listing exactly them', async () => {
    firstRun = await runSchedule(SCHEDULE, day, correlation('run-1'));
    expectEqual(firstRun.scheduledAt, `${day}T17:00:00Z`, 'scheduledAt');
    // A run reminds every member of the stack with open habits that day, earlier smoke runs'
    // members included, so it gets the reminder run's own limit (SC-002), not 15 s.
    const [entry, ...more] = await waitForEntries({ userId: open.userId, kind: 'reminder', about: day }, 1, {
      timeoutMs: 60_000,
      what: 'the reminder',
    });
    expect(entry !== undefined && more.length === 0, `expected one reminder, got ${more.length + 1}`);
    expectEqual(entry.notificationId, `reminder:${open.userId}:${day}`, 'notificationId');
    expectEqual(entry.eventId, firstRun.eventId, 'eventId');
    expectEqual(entry.correlationId, correlation('run-1'), 'correlationId');
    const listed = (entry.details.openHabits as Array<{ habitId: string }>).map((h) => h.habitId);
    expectEqual(listed.join(','), [...openHabits].sort().join(','), 'openHabits, sorted by habitId');

    await waitForProcessed(correlation('run-1'), 1);
    for (const member of [settled, closed]) {
      expectEqual((await notificationEntries({ userId: member.userId, kind: 'reminder', about: day })).length, 0, 'reminders for a member with nothing open');
    }
  });

  await ctx.step('a second run for the same day adds nothing', async () => {
    await runSchedule(SCHEDULE, day, correlation('run-2'));
    await waitForProcessed(correlation('run-2'), 1);
    expectEqual((await notificationEntries({ kind: 'reminder', about: day, correlationId: correlation('run-2') })).length, 0, 'entries from the second run');
    expectEqual((await notificationEntries({ userId: open.userId, kind: 'reminder', about: day })).length, 1, 'reminders for the member');
  });

  await ctx.step('republishing the habit events, then running again, adds nothing and brings back no closed habit', async () => {
    const events = (await recentEvents(setup)).filter((e) => HABIT_EVENTS.includes(e.detailType));
    expectEqual(events.length, setupEvents - 4, 'habit events on the bus');
    await republish(events);
    await waitForProcessed(setup, setupEvents + events.length);

    await runSchedule(SCHEDULE, day, correlation('run-3'));
    await waitForProcessed(correlation('run-3'), 1);
    for (const member of members) {
      const expected = member === open ? 1 : 0;
      expectEqual((await notificationEntries({ userId: member.userId, kind: 'reminder', about: day })).length, expected, 'reminders after republishing');
    }
  });

  // --- US2 (T044): streak and badge milestones ---------------------------------------------------------
  const today = utcToday();
  let walker: SmokeUser | undefined;
  let walkerHabit = '';
  await ctx.step('a fresh member logs a first done day through Tracking: one first-step badge entry within 10 s, under the request', async () => {
    walker = await registerSmokeUser(teamId, 'Smoke Notified');
    walkerHabit = await createHabit(walker.token, 'hydration');
    const logged = await api('PUT', `${TRACKING_URL}/habits/${walkerHabit}/entries/${today}`, {
      token: walker.token,
      body: { status: 'done' },
      correlationId: correlation('log-done'),
    });
    expect(logged.status === 200 || logged.status === 201, `log today: status ${logged.status}`);
    const [badge, ...more] = await waitForEntries({ userId: walker.userId, kind: 'badge-awarded' }, 1, { timeoutMs: 10_000, what: 'the first-step entry' });
    expect(badge !== undefined && more.length === 0, `expected one badge entry, got ${more.length + 1}`);
    expectEqual(badge.details.badgeId, 'first-step', 'badgeId');
    expectEqual(badge.correlationId, correlation('log-done'), 'correlationId');
    expectEqual(Object.keys(badge.details).join(','), 'badgeId', 'badge details');
  });
  if (!walker) {
    return;
  }
  const member = walker;

  await ctx.step('the two days before today seeded done: the streak reaches 3 and one streak-milestone entry says 3', async () => {
    for (const days of [-2, -1]) {
      await seedActivityLogged({
        userId: member.userId,
        teamId,
        habitId: walkerHabit,
        activityType: 'hydration',
        activityDate: addDays(today, days),
        status: 'done',
        correlationId: correlation('seed'),
      });
    }
    const [streak, ...more] = await waitForEntries({ userId: member.userId, kind: 'streak-milestone' }, 1, { timeoutMs: 20_000, what: 'the streak entry' });
    expect(streak !== undefined && more.length === 0, `expected one streak entry, got ${more.length + 1}`);
    expectEqual(milestoneOf(streak), 3, 'milestone');
    expectEqual(streak.details.habitId, walkerHabit, 'habitId');
    expectEqual(streak.details.activityType, 'hydration', 'activityType');
    expectEqual(streak.notificationId, `streak-milestone:${walkerHabit}:3`, 'notificationId');
  });

  await ctx.step('republishing the BadgeAwarded and StreakUpdated adds no entry', async () => {
    const badges = (await recentEvents(correlation('log-done'))).filter((e) => e.detailType === 'BadgeAwarded');
    const streaks = (await recentEvents(correlation('seed'))).filter((e) => e.detailType === 'StreakUpdated' && e.detail.data.currentStreak === 3);
    expectEqual(badges.length, 1, 'BadgeAwarded events');
    expectEqual(streaks.length, 1, 'StreakUpdated events reaching 3');
    const before = [await processedCount(correlation('log-done')), await processedCount(correlation('seed'))] as const;
    await republish([...badges, ...streaks]);
    await waitForProcessed(correlation('log-done'), before[0] + 1);
    await waitForProcessed(correlation('seed'), before[1] + 1);
    expectEqual((await notificationEntries({ userId: member.userId, kind: 'badge-awarded' })).length, 1, 'badge entries');
    expectEqual((await notificationEntries({ userId: member.userId, kind: 'streak-milestone' })).length, 1, 'streak entries');
  });

  // --- US3 (T050): challenge updates, and the minimum group size -----------------------------------------
  const teamA: SmokeUser[] = [];
  const teamB: SmokeUser[] = [];
  let challengeId = '';
  await ctx.step('three members join "Smoke Notifications A" and two "Smoke Notifications B"; a challenge for today has target 1', async () => {
    const adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    const a = await ensureTeam(adminToken, TEAM_OF_THREE);
    const b = await ensureTeam(adminToken, TEAM_OF_TWO);
    for (const team of [a, a, a]) teamA.push(await registerSmokeUser(team, 'Smoke Notified'));
    for (const team of [b, b]) teamB.push(await registerSmokeUser(team, 'Smoke Notified'));
    const name = `smoke-challenge-${randomBytes(6).toString('hex')}`;
    const description = `smoke-description-${randomBytes(6).toString('hex')}`;
    sensitive.push(name, description);
    const created = await challengeApi.create(adminToken, today, {
      name,
      description,
      activityType: 'exercise',
      startDate: today,
      endDate: addDays(today, 13),
      target: 1,
    });
    expectEqual(created.status, 201, 'create challenge status');
    challengeId = created.body.id;
  });
  if (!challengeId) {
    return;
  }
  const participants = [...teamA, ...teamB];

  await ctx.step('all five join and log a done exercise day: five challenge-joined entries, one each', async () => {
    for (const [i, p] of participants.entries()) {
      const joined = await challengeApi.join(p.token, challengeId, today, correlation(`join-${i}`));
      expectEqual(joined.status, 201, 'join status');
    }
    for (const [i, p] of participants.entries()) {
      const habit = await createHabit(p.token, 'exercise');
      const logged = await api('PUT', `${TRACKING_URL}/habits/${habit}/entries/${today}`, {
        token: p.token,
        body: { status: 'done' },
        correlationId: correlation(`exercise-${i}`),
      });
      expect(logged.status === 200 || logged.status === 201, `log exercise: status ${logged.status}`);
    }
    for (const p of participants) {
      const [joined, ...more] = await waitForEntries({ userId: p.userId, kind: 'challenge-joined' }, 1, { what: 'the join entry' });
      expect(joined !== undefined && more.length === 0, `expected one join entry, got ${more.length + 1}`);
      expectEqual(joined.details.challengeId, challengeId, 'challengeId');
      expectEqual(joined.details.target, 1, 'target');
    }
  });

  await ctx.step("each A member's team milestones end with 100 for 3 participants, none twice; B, below 3, gets none", async () => {
    for (const p of teamA) {
      const entries = await waitUntil(
        () => notificationEntries({ userId: p.userId, kind: 'team-milestone' }),
        (found) => found.some((e) => milestoneOf(e) === 100),
        'the 100 team milestone',
        30_000,
        1000,
      );
      const ids = entries.map((e) => e.notificationId);
      expectEqual(new Set(ids).size, ids.length, 'distinct notificationIds');
      const last = entries.reduce((a, e) => (milestoneOf(e) > milestoneOf(a) ? e : a));
      expectEqual(milestoneOf(last), 100, 'highest milestone');
      expectEqual(last.details.participants, 3, 'participants');
      expectEqual(last.details.challengeId, challengeId, 'challengeId');
    }
    for (const p of teamB) {
      expectEqual((await notificationEntries({ userId: p.userId, kind: 'team-milestone' })).length, 0, 'team milestones for a team of 2');
    }
  });

  // --- US4 (T055): operators set poison aside, find entries under their label, and find no personal value ---
  const poisonUser = randomUUID();
  await ctx.step('a HabitCreated with invalid data is set aside within 60 s, naming the property; a valid event after it still gets its entry within 10 s', async () => {
    const now = () => new Date().toISOString();
    const poisonId = randomUUID();
    const poison = {
      eventId: poisonId,
      schemaVersion: 1,
      occurredAt: now(),
      correlationId: correlation('poison'),
      data: { habitId: 'not-a-uuid', userId: poisonUser, teamId: randomUUID(), activityType: 'hydration', visibility: 'private' },
    };
    expectEqual(
      (await putEvents([{ Source: 'teampulse.habit', DetailType: 'HabitCreated', EventBusName: 'teampulse', Detail: JSON.stringify(poison) }])).FailedEntryCount,
      0,
      'poison entries the bus rejected',
    );
    const valid = {
      eventId: randomUUID(),
      schemaVersion: 1,
      occurredAt: now(),
      correlationId: correlation('after-poison'),
      data: { userId: poisonUser, badgeId: 'first-step' },
    };
    expectEqual(
      (await putEvents([{ Source: 'teampulse.challenge', DetailType: 'BadgeAwarded', EventBusName: 'teampulse', Detail: JSON.stringify(valid) }])).FailedEntryCount,
      0,
      'valid entries the bus rejected',
    );
    const [badge] = await waitForEntries({ userId: poisonUser, kind: 'badge-awarded' }, 1, { timeoutMs: 10_000, what: 'the entry after the poison message' });
    expectEqual(badge?.eventId, valid.eventId, 'the entry after the poison message');

    const moved = await waitUntil(
      async () => (await queueDeadLetters()).filter((m) => m.eventId === poisonId),
      (found) => found.length > 0,
      'the poison message in the notification dead-letter queue',
      60_000,
      1000,
    );
    expectEqual(moved.length, 1, 'dead-lettered copies of the poison message');
    expectEqual(moved[0]!.errorCode, 'InvalidEvent', 'errorCode');
    expect(moved[0]!.errorMessage?.includes('habitId') === true, `errorMessage names the property: ${moved[0]!.errorMessage}`);
    expect(moved[0]!.errorMessage?.includes('not-a-uuid') === false, 'errorMessage repeats the invalid value');
  });

  const everyone = [...members, member, ...teamA, ...teamB];
  const runEntries = async () =>
    (await Promise.all([...everyone.map((u) => u.userId), poisonUser].map((userId) => notificationEntries({ userId })))).flat();

  await ctx.step('every entry of this run is found under its label by userId, and its body never reaches the operational stream', async () => {
    const entries = await runEntries();
    expect(entries.length >= everyone.length, `expected at least ${everyone.length} entries for this run, found ${entries.length}`);
    for (const entry of entries) {
      const lines = await lokiQuery(`{service_name="notification"} |= ${JSON.stringify(entry.notificationId)}`, 100);
      const labelled = lines.filter((l) => l.labels.teampulse_log_stream === 'notifications');
      const operational = lines.filter((l) => l.labels.teampulse_log_stream !== 'notifications');
      expect(labelled.length > 0, `${entry.notificationId} isn't found under the notifications label`);
      expect(
        operational.every((l) => !l.line.includes('"deliveredAt"')),
        `${entry.notificationId}: an entry body is in the operational stream`,
      );
    }
  });

  await ctx.step('no habit name, challenge name, email or token of this run is in Loki, the entries or the dead-letter listing', async () => {
    const values = [...sensitive, ...everyone.flatMap((u) => [u.email, u.token, u.token.split('.')[2]!])];
    const entries = JSON.stringify(await runEntries());
    const listing = JSON.stringify(await queueDeadLetters());
    for (const value of values) {
      expectEqual(await lokiCount(value), 0, 'Loki entries containing a habit name, challenge name, email or token');
      expect(!entries.includes(value), 'a notification entry contains a habit name, challenge name, email or token');
      expect(!listing.includes(value), 'the dead-letter listing contains a habit name, challenge name, email or token');
    }
  });
});
