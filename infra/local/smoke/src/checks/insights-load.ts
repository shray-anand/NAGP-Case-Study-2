// INSIGHTS_LOAD_MEMBERS members (default 10) in one fresh team log today as done at once
// (specs/006-insights-manager-view SC-001, SC-002, SC-008, research R12, task T051):
// - each member's own analytics show the day within 5 s of their log in 95% of cases (SC-001);
// - each team bucket is shown within 5 s of its third contributor's log: today's exercise bucket from
//   the burst, then one bucket each for the four other types, logged by three members at once (with five
//   samples the 95th percentile is their maximum); the exercise bucket counts every member within 10 s;
// - with 90 days seeded for one member and two types, 90-day reads answer within 1 s at p95 (SC-008).
// A warm-up log in another team comes first and isn't measured (research R18). Named-only, never in `all`.
// Run it on a freshly reset stack: DynamoDB Local serves only about 8-16 writes a second
// (specs/004-event-pipeline-streaks research R17).
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { seedActivityLogged } from '../bus-seed.ts';
import { ensureTeam } from '../challenge-client.ts';
import { HABITS_URL, TRACKING_URL, api, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, registerSmokeUser, signIn } from '../identity-client.ts';
import { insightApi, type AnalyticsQuery, type TeamAnalytics } from '../insight-client.ts';
import { addDays } from '../streak-client.ts';

// Empty or unset means the default. Compose passes it from the host shell (`smoke` in compose.yaml).
const MEMBERS = Number(process.env.INSIGHTS_LOAD_MEMBERS?.trim() || 10);
const SETUP_BATCH = 10;
const VISIBLE_LIMIT_MS = 5_000;
const EVERY_MEMBER_LIMIT_MS = 10_000;
const READ_P95_LIMIT_MS = 1_000;
const READS = 20;
const SEEDED_DAYS = 89;
const SEED_LIMIT_MS = 180_000;
const OTHER_TYPES = ['hydration', 'sleep', 'mindfulness', 'nutrition'] as const;

const p95 = (values: number[]): number => [...values].sort((a, b) => a - b)[Math.ceil(values.length * 0.95) - 1]!;
const summary = (values: number[]): string => {
  const sorted = [...values].sort((a, b) => a - b);
  return `p50 ${Math.round(sorted[Math.floor(sorted.length / 2)]!)} ms, p95 ${Math.round(p95(values))} ms, max ${Math.round(sorted.at(-1)!)} ms`;
};

/** Reads that failed or timed out while polling, counted for the report. */
let failedReads = 0;

/**
 * Polls `read` once a second, as the app's reads would, until `done`; the time from `start`, or Infinity after
 * `limitMs` (30 s). A read that throws (a client timeout while DynamoDB Local is saturated) counts as "not shown yet", so the
 * time measured includes it and the poll never rejects in the background.
 */
async function timeUntil(start: number, read: () => Promise<boolean>, limitMs = 30_000): Promise<number> {
  const deadline = start + limitMs;
  while (performance.now() < deadline) {
    try {
      if (await read()) {
        return performance.now() - start;
      }
    } catch {
      failedReads++;
    }
    await sleep(1000);
  }
  return Number.POSITIVE_INFINITY;
}

interface Member {
  token: string;
  userId: string;
  habits: Map<string, string>;
}

register('insights-load', async (ctx) => {
  if (!Number.isInteger(MEMBERS) || MEMBERS < 3) {
    await ctx.step('INSIGHTS_LOAD_MEMBERS is a whole number from 3', async () => {
      expect(false, `INSIGHTS_LOAD_MEMBERS is "${process.env.INSIGHTS_LOAD_MEMBERS}"`);
    });
    return;
  }
  const run = randomBytes(4).toString('hex');
  const today = utcToday();
  const day: AnalyticsQuery = { today, from: today, to: today };
  let teamId = '';
  let manager = '';
  const members: Member[] = [];

  const createHabit = async (token: string, activityType: string): Promise<string> => {
    const created = await api('POST', HABITS_URL, {
      token,
      body: { name: `smoke-load-${randomBytes(6).toString('hex')}`, activityType },
      // The first habit on a fresh stack meets Habit's cold start.
      timeoutMs: 30_000,
    });
    expectEqual(created.status, 201, 'create habit status');
    return ((await created.json()) as { id: string }).id;
  };
  const log = async (member: Member, type: string): Promise<number> => {
    const response = await api('PUT', `${TRACKING_URL}/habits/${member.habits.get(type)}/entries/${today}`, {
      token: member.token,
      body: { status: 'done' },
      timeoutMs: 30_000,
    });
    expect(response.status === 200 || response.status === 201, `log today: status ${response.status}`);
    return performance.now();
  };
  // A read that fails while polling counts as "not shown yet", as it does for the members' own reads: the
  // time until the figure is shown then includes the failure. DynamoDB Local (a JVM) can stall for a few
  // seconds in the burst, and a rejection here would escape the step that polls in the background.
  let unavailable = 0;
  const bucket = async (type: string) => {
    const result = await insightApi.getTeam(manager, teamId, { ...day, activityType: type });
    if (result.status !== 200) {
      unavailable++;
      return undefined;
    }
    return (result.body as TeamAnalytics).activityTypes[0]!.days[0]!;
  };

  await ctx.step(`${MEMBERS} members in a fresh team each create an exercise habit; three also one of each other type`, async () => {
    const adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    // An administrator reads any team (FR-009), so it stands in for the team's manager here.
    manager = adminToken;
    teamId = await ensureTeam(adminToken, `Smoke Insights Load ${run}`);
    const users: Array<{ token: string; userId: string }> = [];
    for (let start = 0; start < MEMBERS; start += SETUP_BATCH) {
      users.push(
        ...(await Promise.all(Array.from({ length: Math.min(SETUP_BATCH, MEMBERS - start) }, () => registerSmokeUser(teamId, 'Smoke Load')))),
      );
    }
    // Habits one at a time: creating a habit is a serializable transaction (slice 4), and ten at once on a
    // fresh database can run out of retries. Only the logging burst below is measured.
    for (const [i, user] of users.entries()) {
      const habits = new Map<string, string>();
      for (const type of i < 3 ? ['exercise', ...OTHER_TYPES] : ['exercise']) {
        habits.set(type, await createHabit(user.token, type));
      }
      members.push({ token: user.token, userId: user.userId, habits });
    }
  });
  if (members.length !== MEMBERS) {
    return;
  }

  // Not measured: on a fresh stack the first log meets every component cold (Tracking's first write, the
  // outbox's first publish, each function's first DynamoDB transaction, Insight's first read), which took
  // about 14 s even with 5 members (research R18). SC-001 and SC-002 are about a running system, so a member
  // of another team logs once first and waits until it is shown.
  await ctx.step('warm-up (not measured): one member of another team logs a day and sees it', async () => {
    const adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    const user = await registerSmokeUser(await ensureTeam(adminToken, `Smoke Insights Load warm-up ${run}`), 'Smoke Load');
    const warm: Member = { token: user.token, userId: user.userId, habits: new Map([['exercise', await createHabit(user.token, 'exercise')]]) };
    const took = await timeUntil(await log(warm, 'exercise'), async () => {
      const result = await insightApi.getMine(warm.token, { ...day, activityType: 'exercise' });
      return result.status === 200 && result.body.total.done === 1;
    });
    console.log(`      the warm-up log was shown after ${Math.round(took)} ms`);
    expect(Number.isFinite(took), "the warm-up log wasn't shown within 30 s");
  });

  failedReads = 0;
  const visible: number[] = [];
  const bucketSamples: number[] = [];
  await ctx.step(`the burst: every member logs today at once; own analytics within ${VISIBLE_LIMIT_MS / 1000} s at p95 (SC-001)`, async () => {
    const returned: number[] = [];
    let resolveThird!: (at: number) => void;
    const thirdReturned = new Promise<number>((resolve) => (resolveThird = resolve));
    const own = members.map(async (member) => {
      const at = await log(member, 'exercise');
      returned.push(at);
      if (returned.length === 3) {
        resolveThird(at);
      }
      return timeUntil(at, async () => {
        const result = await insightApi.getMine(member.token, { ...day, activityType: 'exercise' });
        return result.status === 200 && result.body.total.done === 1;
      });
    });
    // SC-002's first sample: from the third member's log until the exercise bucket is shown.
    const firstBucket = thirdReturned.then((at) => timeUntil(at, async () => (await bucket('exercise'))?.withheld === false));
    visible.push(...(await Promise.all(own)));
    bucketSamples.push(await firstBucket);
    console.log(`      own analytics visible after the log: ${summary(visible)} (reads timed out while polling: ${failedReads})`);
    expect(p95(visible) <= VISIBLE_LIMIT_MS, `p95 ${Math.round(p95(visible))} ms is over ${VISIBLE_LIMIT_MS} ms`);
  });

  await ctx.step(`today's exercise bucket counts every member within ${EVERY_MEMBER_LIMIT_MS / 1000} s`, async () => {
    const start = performance.now();
    const took = await timeUntil(start, async () => (await bucket('exercise'))?.contributors === MEMBERS);
    console.log(`      every member counted ${Math.round(took)} ms after the burst's checks`);
    expect(took <= EVERY_MEMBER_LIMIT_MS, `the bucket didn't count ${MEMBERS} members within ${EVERY_MEMBER_LIMIT_MS} ms`);
    const counted = await bucket('exercise');
    expect(counted !== undefined, 'getTeamAnalytics answered after the burst');
    expectEqual(counted!.done, MEMBERS, 'done in the bucket');
  });

  await ctx.step(`one bucket per other type, each shown within ${VISIBLE_LIMIT_MS / 1000} s of its third log (SC-002)`, async () => {
    for (const type of OTHER_TYPES) {
      const times = await Promise.all(members.slice(0, 3).map((member) => log(member, type)));
      const third = Math.max(...times);
      bucketSamples.push(await timeUntil(third, async () => (await bucket(type))?.withheld === false));
    }
    console.log(`      buckets shown after their third log: ${bucketSamples.map((s) => Math.round(s)).join(', ')} ms`);
    console.log(`      reads that answered 503 or failed while polling: ${unavailable} team, ${failedReads} timed out`);
    expect(Math.max(...bucketSamples) <= VISIBLE_LIMIT_MS, `a bucket took ${Math.round(Math.max(...bucketSamples))} ms`);
  });

  const range: AnalyticsQuery = { today, from: addDays(today, -SEEDED_DAYS), to: today };
  await ctx.step(`${SEEDED_DAYS} earlier days are seeded on the bus for one member and two types`, async () => {
    const member = members[0]!;
    for (const type of ['exercise', 'hydration']) {
      for (let back = SEEDED_DAYS; back >= 1; back--) {
        await seedActivityLogged({
          userId: member.userId,
          teamId,
          habitId: member.habits.get(type)!,
          activityType: type,
          activityDate: addDays(today, -back),
          status: back % 4 === 0 ? 'missed' : 'done',
          correlationId: `smoke-insights-load-${run}-seed`,
        });
      }
    }
    const expected = 2 * (SEEDED_DAYS + 1);
    // Setup for SC-008, not a measurement: 178 events take three consumers' writes each, and DynamoDB Local
    // serves about 8-16 writes a second, so this waits up to 3 minutes.
    const took = await timeUntil(
      performance.now(),
      async () => {
        const result = await insightApi.getMine(member.token, range);
        return result.status === 200 && result.body.total.done + result.body.total.missed === expected;
      },
      SEED_LIMIT_MS,
    );
    console.log(`      the seeded days were all counted after ${Math.round(took)} ms`);
    expect(Number.isFinite(took), `the seeded days weren't all counted within ${SEED_LIMIT_MS / 1000} s`);
  });

  await ctx.step(`90-day reads answer within ${READ_P95_LIMIT_MS} ms at p95, for one type and for all (SC-008)`, async () => {
    const member = members[0]!;
    const reads: Array<[string, () => Promise<number>]> = [
      ['getMyAnalytics, all types', () => insightApi.getMine(member.token, range).then((r) => r.status)],
      ['getMyAnalytics, exercise', () => insightApi.getMine(member.token, { ...range, activityType: 'exercise' }).then((r) => r.status)],
      ['getTeamAnalytics, all types', () => insightApi.getTeam(manager, teamId, range).then((r) => r.status)],
      ['getTeamAnalytics, exercise', () => insightApi.getTeam(manager, teamId, { ...range, activityType: 'exercise' }).then((r) => r.status)],
    ];
    const over: string[] = [];
    for (const [name, read] of reads) {
      const times: number[] = [];
      for (let i = 0; i < READS; i++) {
        const start = performance.now();
        expectEqual(await read(), 200, `${name} status`);
        times.push(performance.now() - start);
      }
      console.log(`      ${name}: ${summary(times)}`);
      if (p95(times) > READ_P95_LIMIT_MS) {
        over.push(`${name} p95 ${Math.round(p95(times))} ms`);
      }
    }
    expectEqual(over.join('; '), '', 'reads over 1 s at p95');
  });
});
