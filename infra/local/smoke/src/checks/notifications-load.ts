// Notification latency under load (specs/007-notifications-reminders FR-032, SC-001, SC-002,
// research R14, task T057):
// - NOTIFICATIONS_LOAD_ACTIVE fresh members (default 10) act at once, and each kind is timed from the
//   member's request to its entry in Loki, p95 at most 10 s: the challenge-joined entry after a join;
//   the badge-awarded entry after a first done day logged through Tracking; the streak-milestone
//   entry for 3 after two earlier done days of the same habit are seeded on the bus (seeding first
//   would award the badge at seed time);
// - NOTIFICATIONS_LOAD_MEMBERS fresh members (default 50) with 2 habits each, half the habits logged
//   for tomorrow on the bus: one run of the schedule for tomorrow delivers every expected reminder
//   within 60 s (SC-002).
// A warm-up member of another team logs a first done day before the timed steps and isn't measured:
// on a freshly started stack, Tracking's first request and its first call to Habit take several
// seconds that have nothing to do with delivery (specs/007-notifications-reminders research R19, as
// slice 7's insights-load does, its research R18).
// Named-only, never in `all`. Run it on a freshly reset stack: DynamoDB Local serves only about 8-16
// writes a second (specs/004-event-pipeline-streaks research R17).
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { seedActivityLogged } from '../bus-seed.ts';
import { challengeApi, ensureTeam } from '../challenge-client.ts';
import { HABITS_URL, TRACKING_URL, api, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, ensureSmokeTeam, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import { lokiQuery } from '../loki.ts';
import { NOTIFICATIONS_STREAM, runSchedule, waitForEntries, waitForProcessed, type NotificationEntry } from '../notifications.ts';
import { addDays } from '../streak-client.ts';

// Empty or unset means the default. Compose passes them from the host shell (`smoke` in compose.yaml).
const ACTIVE = Number(process.env.NOTIFICATIONS_LOAD_ACTIVE?.trim() || 10);
const MEMBERS = Number(process.env.NOTIFICATIONS_LOAD_MEMBERS?.trim() || 50);
const SETUP_BATCH = 10;
const ENTRY_P95_LIMIT_MS = 10_000;
const RUN_LIMIT_MS = 60_000;
const SCHEDULE = 'reminder-due-daily';

const p95 = (values: number[]): number => [...values].sort((a, b) => a - b)[Math.ceil(values.length * 0.95) - 1]!;
const summary = (values: number[]): string => {
  const sorted = [...values].sort((a, b) => a - b);
  return `p50 ${Math.round(sorted[Math.floor(sorted.length / 2)]!)} ms, p95 ${Math.round(p95(values))} ms, max ${Math.round(sorted.at(-1)!)} ms`;
};

/** Registers `count` members of `teamId`, ten at a time. */
async function registerMembers(teamId: string, count: number): Promise<SmokeUser[]> {
  const users: SmokeUser[] = [];
  for (let start = 0; start < count; start += SETUP_BATCH) {
    users.push(
      ...(await Promise.all(Array.from({ length: Math.min(SETUP_BATCH, count - start) }, () => registerSmokeUser(teamId, 'Smoke Notified Load')))),
    );
  }
  return users;
}

/** Creates a habit and returns its ID. */
async function createHabit(token: string, activityType: string, correlationId: string): Promise<string> {
  const created = await api('POST', HABITS_URL, {
    token,
    body: { name: `smoke-habit-${randomBytes(6).toString('hex')}`, activityType },
    correlationId,
  });
  expectEqual(created.status, 201, 'create habit status');
  return ((await created.json()) as { id: string }).id;
}

/**
 * Polls Loki every 500 ms for entries of `kind` whose correlation ID starts with `prefix`, until every
 * member in `started` has one that `accept` takes, or 30 s pass. Returns, per member, the time from
 * its start to the poll that first saw its entry (Infinity when none came).
 */
async function timeToEntries(
  kind: NotificationEntry['kind'],
  prefix: string,
  started: Map<string, number>,
  accept: (entry: NotificationEntry) => boolean = () => true,
): Promise<number[]> {
  const seen = new Map<string, number>();
  const deadline = performance.now() + 30_000;
  const query = `${NOTIFICATIONS_STREAM} | kind=${JSON.stringify(kind)} | correlationId=~${JSON.stringify(`${prefix}.*`)}`;
  while (seen.size < started.size && performance.now() < deadline) {
    const lines = await lokiQuery(query, 2000);
    const now = performance.now();
    for (const { line } of lines) {
      const entry = JSON.parse(line) as NotificationEntry;
      const start = started.get(entry.userId);
      if (start !== undefined && !seen.has(entry.userId) && accept(entry)) {
        seen.set(entry.userId, now - start);
      }
    }
    if (seen.size < started.size) {
      await sleep(500);
    }
  }
  return [...started.keys()].map((userId) => seen.get(userId) ?? Number.POSITIVE_INFINITY);
}

register('notifications-load', async (ctx) => {
  if (![ACTIVE, MEMBERS].every((n) => Number.isInteger(n) && n >= 1)) {
    await ctx.step('NOTIFICATIONS_LOAD_ACTIVE and NOTIFICATIONS_LOAD_MEMBERS are whole numbers from 1', async () => {
      expect(false, `NOTIFICATIONS_LOAD_ACTIVE is "${process.env.NOTIFICATIONS_LOAD_ACTIVE}", NOTIFICATIONS_LOAD_MEMBERS is "${process.env.NOTIFICATIONS_LOAD_MEMBERS}"`);
    });
    return;
  }
  const run = randomBytes(4).toString('hex');
  const prefix = (what: string) => `smoke-notifications-load-${run}-${what}-`;
  const today = utcToday();
  let teamId = '';
  let challengeId = '';
  const active: Array<SmokeUser & { habitId: string }> = [];

  await ctx.step(`${ACTIVE} members register and each creates a hydration habit; a challenge for today is created`, async () => {
    const adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    teamId = await ensureSmokeTeam(adminToken);
    const created = await challengeApi.create(adminToken, today, {
      name: `smoke-load-${run}`,
      activityType: 'hydration',
      startDate: today,
      endDate: addDays(today, 29),
      target: 5,
    });
    expectEqual(created.status, 201, 'create challenge status');
    challengeId = created.body.id;
    for (const user of await registerMembers(teamId, ACTIVE)) {
      active.push({ ...user, habitId: await createHabit(user.token, 'hydration', prefix('setup')) });
    }
  });
  if (active.length < ACTIVE) {
    return;
  }

  await ctx.step('warm-up (not measured): a member of another team logs a first done day and gets the badge entry', async () => {
    const adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    const user = await registerSmokeUser(await ensureTeam(adminToken, `Smoke Notifications Load warm-up ${run}`), 'Smoke Notified Load');
    const habitId = await createHabit(user.token, 'hydration', prefix('warm-up'));
    const started = performance.now();
    const logged = await api('PUT', `${TRACKING_URL}/habits/${habitId}/entries/${today}`, {
      token: user.token,
      body: { status: 'done' },
      correlationId: prefix('warm-up'),
      timeoutMs: 30_000,
    });
    expectEqual(logged.status, 201, 'warm-up log status');
    await waitForEntries({ userId: user.userId, kind: 'badge-awarded' }, 1, { timeoutMs: 30_000, what: 'the warm-up badge entry' });
    console.log(`      the warm-up badge entry arrived after ${Math.round(performance.now() - started)} ms`);
  });

  const report = (kind: string, times: number[]) => {
    console.log(`notifications-load: ${kind} entry in Loki ${summary(times)}`);
    expect(p95(times) <= ENTRY_P95_LIMIT_MS, `${kind} p95 ${Math.round(p95(times))} ms is over ${ENTRY_P95_LIMIT_MS} ms`);
  };

  await ctx.step(`${ACTIVE} members join at once: each challenge-joined entry in Loki within 10 s at p95 (SC-001)`, async () => {
    const started = new Map<string, number>();
    const statuses = await Promise.all(
      active.map(async (user, i) => {
        started.set(user.userId, performance.now());
        return (await challengeApi.join(user.token, challengeId, today, `${prefix('join')}${i}`)).status;
      }),
    );
    expect(statuses.every((s) => s === 201), `join statuses: ${statuses.join(', ')}`);
    report('challenge-joined', await timeToEntries('challenge-joined', prefix('join'), started));
  });

  await ctx.step(`${ACTIVE} members log a first done day at once: each badge-awarded entry in Loki within 10 s at p95 (SC-001)`, async () => {
    const started = new Map<string, number>();
    const statuses = await Promise.all(
      active.map(async (user, i) => {
        started.set(user.userId, performance.now());
        const response = await api('PUT', `${TRACKING_URL}/habits/${user.habitId}/entries/${today}`, {
          token: user.token,
          body: { status: 'done' },
          correlationId: `${prefix('badge')}${i}`,
          timeoutMs: 30_000,
        });
        await response.arrayBuffer();
        return response.status;
      }),
    );
    expect(statuses.every((s) => s === 201), `log statuses: ${statuses.join(', ')}`);
    report('badge-awarded', await timeToEntries('badge-awarded', prefix('badge'), started, (e) => e.details.badgeId === 'first-step'));
  });

  await ctx.step(`two earlier done days are seeded for each at once: each 3-day streak-milestone entry in Loki within 10 s at p95 (SC-001)`, async () => {
    const started = new Map<string, number>();
    await Promise.all(
      active.map(async (user, i) => {
        started.set(user.userId, performance.now());
        for (const days of [-2, -1]) {
          await seedActivityLogged({
            userId: user.userId,
            teamId,
            habitId: user.habitId,
            activityType: 'hydration',
            activityDate: addDays(today, days),
            status: 'done',
            correlationId: `${prefix('streak')}${i}`,
          });
        }
      }),
    );
    report('streak-milestone', await timeToEntries('streak-milestone', prefix('streak'), started, (e) => e.details.milestone === 3));
  });

  const day = addDays(today, 1);
  const expected = new Map<string, string[]>();
  /** Load members with every habit logged for the day: no reminder. */
  const settled = new Set<string>();
  /** Set once every setup event has been processed: the run is only meaningful after that. */
  let setupDone = false;
  await ctx.step(`${MEMBERS} more members create 2 habits each; half the habits are logged for ${day} on the bus; the worker takes them all in`, async () => {
    const users = await registerMembers(teamId, MEMBERS);
    const setup = `${prefix('remind')}setup`;
    let events = 0;
    for (let start = 0; start < users.length; start += SETUP_BATCH) {
      await Promise.all(
        users.slice(start, start + SETUP_BATCH).map(async (user, j) => {
          const i = start + j;
          const habits = [await createHabit(user.token, 'sleep', setup), await createHabit(user.token, 'exercise', setup)];
          // Members 0 mod 4 log both, 1 mod 4 neither, the rest the first: half of all habits.
          const logged = i % 4 === 0 ? habits : i % 4 === 1 ? [] : habits.slice(0, 1);
          for (const habitId of logged) {
            await seedActivityLogged({ userId: user.userId, teamId, habitId, activityType: 'sleep', activityDate: day, status: 'done', correlationId: setup });
          }
          events += habits.length + logged.length;
          const open = habits.filter((h) => !logged.includes(h)).sort();
          if (open.length > 0) {
            expected.set(user.userId, open);
          } else {
            settled.add(user.userId);
          }
        }),
      );
    }
    await waitForProcessed(setup, events, 180_000);
    setupDone = true;
  });

  await ctx.step(`one run for ${day} delivers every expected reminder within 60 s (SC-002)`, async () => {
    expect(setupDone && expected.size > 0, 'setup did not finish, so the run would measure nothing');
    const correlationId = `${prefix('remind')}run`;
    const started = performance.now();
    const fired = await runSchedule(SCHEDULE, day, correlationId);
    expectEqual(fired.correlationId, correlationId, 'run correlationId');
    const found = new Map<string, string[]>();
    const query = `${NOTIFICATIONS_STREAM} | kind="reminder" | correlationId=${JSON.stringify(correlationId)}`;
    while ([...expected.keys()].some((u) => !found.has(u)) && performance.now() - started < RUN_LIMIT_MS) {
      await sleep(1000);
      for (const { line } of await lokiQuery(query, 5000)) {
        const entry = JSON.parse(line) as NotificationEntry;
        const habits = (entry.details.openHabits as Array<{ habitId: string }>).map((h) => h.habitId);
        found.set(entry.userId, habits);
      }
    }
    const elapsed = performance.now() - started;
    const missing = [...expected.keys()].filter((u) => !found.has(u));
    console.log(`notifications-load: ${expected.size - missing.length} of ${expected.size} expected reminders in Loki after ${Math.round(elapsed)} ms`);
    expect(missing.length === 0, `${missing.length} expected reminders missing after ${RUN_LIMIT_MS / 1000} s`);
    for (const [userId, open] of expected) {
      expectEqual(found.get(userId)?.join(','), open.join(','), 'open habits listed');
    }
    expect([...settled].every((u) => !found.has(u)), 'a member with every habit logged was reminded');
  });
});
