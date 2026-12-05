// The event pipeline and streaks end to end (specs/004-event-pipeline-streaks quickstart sections 2, 3,
// 5 and 6; tasks T039, T046, T053, T059). Earlier days are seeded on the bus, because slice 4's logging
// window doesn't allow them on a new habit (spec Assumptions); today always goes through Tracking.
import { randomBytes, randomUUID } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { deadLetters, putEvents, seedActivityLogged, type Seeded } from '../bus-seed.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday, waitForEvent } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, claims, ensureSmokeTeam, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import { lokiCount, lokiQuery } from '../loki.ts';
import { addDays, readStreak, waitForStreak } from '../streak-client.ts';

const STREAK_UPDATED_FIELDS = 'currentStreak,habitId,longestStreak,teamId,userId';

register('streaks', async (ctx) => {
  const run = randomBytes(4).toString('hex');
  const correlation = (step: string) => `smoke-streaks-${run}-${step}`;
  const today = utcToday();
  const names: string[] = [];
  let member: SmokeUser | undefined;
  let teamId = '';

  async function createHabit(token: string): Promise<string> {
    const name = `smoke-habit-${randomBytes(6).toString('hex')}`;
    names.push(name);
    const created = await api('POST', HABITS_URL, { token, body: { name, activityType: 'hydration' } });
    expectEqual(created.status, 201, 'create habit status');
    return ((await created.json()) as { id: string }).id;
  }

  async function log(token: string, habitId: string, day: string, status: 'done' | 'missed', correlationId?: string): Promise<void> {
    const response = await api('PUT', `${TRACKING_URL}/habits/${habitId}/entries/${day}`, {
      token,
      body: { status },
      ...(correlationId === undefined ? {} : { correlationId }),
    });
    expect(response.status === 200 || response.status === 201, `log ${day} as ${status}: status ${response.status}`);
  }

  const seed = (habitId: string, day: string, status: 'done' | 'missed', extra: Partial<Parameters<typeof seedActivityLogged>[0]> = {}) =>
    seedActivityLogged({ userId: member!.userId, teamId, habitId, activityType: 'hydration', activityDate: day, status, ...extra });

  await ctx.step('a member of the smoke team registers', async () => {
    member = await registerSmokeUser(await ensureSmokeTeam(await signIn(ADMIN_EMAIL, await adminPassword())));
    teamId = claims(member.token).team_id;
  });
  if (!member) {
    return;
  }
  const token = member.token;

  // US1 (T039): two seeded days, then today through the API.
  let habitA = '';
  await ctx.step('a new habit reads as no streak yet (0, 0)', async () => {
    habitA = await createHabit(token);
    const streak = await readStreak(token, habitA, today);
    expectEqual(`${streak.currentStreak},${streak.longestStreak}`, '0,0', 'streak');
  });

  await ctx.step('two seeded done days, then today logged done through Tracking: the streak reads 3, 3 within 10 s', async () => {
    await seed(habitA, addDays(today, -2), 'done');
    await seed(habitA, addDays(today, -1), 'done');
    // Let the seeds land first, so today's StreakUpdated is the one that reaches 3.
    await waitForStreak(token, habitA, today, { currentStreak: 2, longestStreak: 2 });
    await log(token, habitA, today, 'done', correlation('log-today'));
    await waitForStreak(token, habitA, today, { currentStreak: 3, longestStreak: 3 });
  });

  await ctx.step('StreakUpdated reaches the bus under the request\'s correlation ID, with IDs and counts only', async () => {
    const event = await waitForEvent(correlation('log-today'), 'StreakUpdated');
    expectEqual(event.source, 'teampulse.tracking', 'source');
    expectEqual(event.detail.schemaVersion, 1, 'schemaVersion');
    expectEqual(Object.keys(event.detail.data).sort().join(','), STREAK_UPDATED_FIELDS, 'data fields');
    expectEqual(event.detail.data.habitId, habitA, 'habitId');
    expectEqual(event.detail.data.userId, member!.userId, 'userId');
    expectEqual(`${event.detail.data.currentStreak},${event.detail.data.longestStreak}`, '3,3', 'values');
    // Since slice 6, challenge-processor consumes StreakUpdated for the streak badges
    // (specs/005-challenges-leaderboards-badges research R11), since slice 7 analytics-aggregator
    // for the streak trend (specs/006-insights-manager-view research R11), and since slice 8 the
    // notification worker for streak milestones (specs/007-notifications-reminders research R11).
    expectEqual(
      [...event.rules].sort().join(','),
      'streak-updated-to-analytics-aggregator,streak-updated-to-challenge-processor,streak-updated-to-notification',
      'StreakUpdated rules',
    );
  });

  await ctx.step('today changed to missed: the streak reads 0, 2', async () => {
    await log(token, habitA, today, 'missed', correlation('log-missed'));
    await waitForStreak(token, habitA, today, { currentStreak: 0, longestStreak: 2 });
  });

  await ctx.step('a brand-new habit: today, then yesterday through the API, grows from 1 to 2 (the walkthrough)', async () => {
    const habitB = await createHabit(token);
    await log(token, habitB, today, 'done');
    await waitForStreak(token, habitB, today, { currentStreak: 1, longestStreak: 1 });
    await log(token, habitB, addDays(today, -1), 'done');
    await waitForStreak(token, habitB, today, { currentStreak: 2, longestStreak: 2 });
  });

  // US2 (T046): late fill, correction and a repeat, on seeded days.
  await ctx.step('a late fill joins the run, a correction splits it, and a repeat changes nothing', async () => {
    const habitC = await createHabit(token);
    const seeds: Seeded[] = [];
    seeds.push(await seed(habitC, addDays(today, -3), 'done'));
    // The dispatcher delivers each event on its own, so seed 1 must land before seed 2 is sent: in the
    // other order, seed 2 would publish the 1, 1 and seed 1 nothing, and the counts below would swap.
    await waitForEvent(seeds[0]!.correlationId, 'StreakUpdated');
    seeds.push(await seed(habitC, addDays(today, -1), 'done'));
    await waitForStreak(token, habitC, today, { currentStreak: 1, longestStreak: 1 });

    const lateFill = await seed(habitC, addDays(today, -2), 'done');
    await waitForStreak(token, habitC, today, { currentStreak: 3, longestStreak: 3 });

    const correction = await seed(habitC, addDays(today, -2), 'missed', {
      previousStatus: 'done',
      occurredAt: new Date(Date.parse(lateFill.occurredAt) + 1000).toISOString(),
    });
    await waitForStreak(token, habitC, today, { currentStreak: 1, longestStreak: 1 });

    // The late fill again, as a redelivery: same event ID, so it is a repeat and changes nothing.
    await seed(habitC, addDays(today, -2), 'done', { eventId: lateFill.eventId, occurredAt: lateFill.occurredAt, correlationId: lateFill.correlationId });
    await sleep(2000);
    const after = await readStreak(token, habitC, today);
    expectEqual(`${after.currentStreak},${after.longestStreak}`, '1,1', 'streak after the repeat');

    for (const [i, s] of [...seeds, lateFill, correction].entries()) {
      const updates = (await recentEvents(s.correlationId)).filter((e) => e.detailType === 'StreakUpdated');
      const expected = i === 1 ? 0 : 1; // the second seed (day −1) leaves 1, 1 as it was
      expectEqual(updates.length, expected, `StreakUpdated events for seed ${i + 1}`);
    }
  });

  // US3 (T053): an event that can never succeed is dead-lettered at once; later events still flow.
  const dlqCorrelation = correlation('invalid');
  await ctx.step('an invalid ActivityLogged is in the dead-letter queue with its reason within 2 minutes', async () => {
    const detail = {
      eventId: randomUUID(),
      schemaVersion: 1,
      occurredAt: new Date().toISOString(),
      correlationId: dlqCorrelation,
      data: { status: 'done' },
    };
    const result = await putEvents([
      { Source: 'teampulse.tracking', DetailType: 'ActivityLogged', EventBusName: 'teampulse', Detail: JSON.stringify(detail) },
    ]);
    expectEqual(result.FailedEntryCount, 0, 'accepted by the bus');
    const deadline = Date.now() + 120_000;
    for (;;) {
      const letter = (await deadLetters()).find((m) => m.correlationId === dlqCorrelation);
      if (letter) {
        expectEqual(letter.errorCode, 'InvalidEvent', 'errorCode');
        expectEqual(letter.eventId, detail.eventId, 'eventId');
        expectEqual(letter.detailType, 'ActivityLogged', 'detailType');
        expect((letter.errorMessage ?? '').includes('/detail/data'), `reason names the data: ${letter.errorMessage}`);
        break;
      }
      expect(Date.now() < deadline, 'the invalid event did not reach the dead-letter queue within 2 minutes');
      await sleep(1000);
    }
  });

  await ctx.step('a valid event sent afterwards is still processed', async () => {
    const habitD = await createHabit(token);
    await log(token, habitD, today, 'done');
    await waitForStreak(token, habitD, today, { currentStreak: 1, longestStreak: 1 });
  });

  // US4 (T059): one correlation ID through every component, and no wellness detail anywhere.
  await ctx.step('Loki holds the request, the delivery and the processing under one correlation ID', async () => {
    const id = correlation('log-today');
    const deadline = Date.now() + 30_000;
    const wanted: Array<[string, string]> = [
      ['tracking', `{service_name="tracking"} | correlationId="${id}"`],
      ['event-dispatcher', `{service_name="event-dispatcher"} | correlationId="${id}" | eventName="event_delivered"`],
      ['streak-processor', `{service_name="streak-processor"} | correlationId="${id}" | eventName="event_processed" | outcome="applied"`],
      ['streak-processor (rejected)', `{service_name="streak-processor"} | correlationId="${dlqCorrelation}" | eventName="event_rejected"`],
    ];
    for (const [service, query] of wanted) {
      while ((await lokiQuery(query)).length === 0) {
        expect(Date.now() < deadline, `no ${service} log entry reached Loki within 30 s (${query})`);
        await sleep(1000);
      }
    }
  });

  await ctx.step('no habit name or token in Loki or in the dead-letter queue', async () => {
    const letters = JSON.stringify(await deadLetters());
    for (const value of [...names, token]) {
      expectEqual(await lokiCount(value), 0, 'Loki entries containing a habit name or the token');
      expect(!letters.includes(value), 'a dead-lettered event holds a habit name or the token');
    }
  });
});
