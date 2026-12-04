// CHALLENGES_LOAD_MEMBERS members (default 10) in two teams join one challenge, then log today as done
// at once (specs/005-challenges-leaderboards-badges SC-001, SC-002, SC-008, research R14, task T082):
// - each member's own progress is readable within 5 s of their log in 95% of cases (SC-001);
// - every ChallengeProgressUpdated reaches the bus within 10 s of its ActivityLogged;
// - each member's first-step badge is readable within 5 s in 95% of cases (SC-002);
// - with 100 challenges, the list follows each filter change within 1 s at p95 (SC-008).
// Named-only, never in `all`. Run it on a freshly reset stack: DynamoDB Local serves only about 8-16
// writes a second (specs/004-event-pipeline-streaks research R17).
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { challengeApi, ensureTeam } from '../challenge-client.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, registerSmokeUser, signIn } from '../identity-client.ts';
import { addDays } from '../streak-client.ts';

// Empty or unset means the default. Compose passes it from the host shell (`smoke` in compose.yaml).
const MEMBERS = Number(process.env.CHALLENGES_LOAD_MEMBERS?.trim() || 10);
const SETUP_BATCH = 10;
const VISIBLE_P95_LIMIT_MS = 5_000;
const BUS_LIMIT_MS = 10_000;
const LIST_P95_LIMIT_MS = 1_000;
const LIST_CHALLENGES = 100;

const p95 = (values: number[]): number => [...values].sort((a, b) => a - b)[Math.ceil(values.length * 0.95) - 1]!;
const summary = (values: number[]): string => {
  const sorted = [...values].sort((a, b) => a - b);
  return `p50 ${Math.round(sorted[Math.floor(sorted.length / 2)]!)} ms, p95 ${Math.round(p95(values))} ms, max ${Math.round(sorted.at(-1)!)} ms`;
};

/** Polls `read` once a second, as the app does (watchProgress), until `done`; the time from `start`, or Infinity after 30 s. */
async function timeUntil(start: number, read: () => Promise<boolean>): Promise<number> {
  const deadline = start + 30_000;
  while (performance.now() < deadline) {
    if (await read()) {
      return performance.now() - start;
    }
    await sleep(1000);
  }
  return Number.POSITIVE_INFINITY;
}

register('challenges-load', async (ctx) => {
  if (!Number.isInteger(MEMBERS) || MEMBERS < 2) {
    await ctx.step('CHALLENGES_LOAD_MEMBERS is a whole number from 2', async () => {
      expect(false, `CHALLENGES_LOAD_MEMBERS is "${process.env.CHALLENGES_LOAD_MEMBERS}"`);
    });
    return;
  }
  const run = randomBytes(4).toString('hex');
  const today = utcToday();
  let adminToken = '';
  let challengeId = '';
  const members: Array<{ token: string; habitId: string; correlationId: string }> = [];

  await ctx.step(`${MEMBERS} members in two teams register, each creates an exercise habit and joins one challenge`, async () => {
    adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    const teams = [await ensureTeam(adminToken, 'Smoke Load A'), await ensureTeam(adminToken, 'Smoke Load B')];
    const created = await challengeApi.create(adminToken, today, {
      name: `smoke-load-${run}`,
      activityType: 'exercise',
      startDate: today,
      endDate: addDays(today, 29),
      target: 5,
    });
    expectEqual(created.status, 201, 'create challenge status');
    challengeId = created.body.id;
    const tokens: string[] = [];
    for (let start = 0; start < MEMBERS; start += SETUP_BATCH) {
      const batch = await Promise.all(
        Array.from({ length: Math.min(SETUP_BATCH, MEMBERS - start) }, async (_, i) =>
          (await registerSmokeUser(teams[(start + i) % 2]!, 'Smoke Load')).token),
      );
      tokens.push(...batch);
    }
    // One at a time: setup, not what this check measures (see streaks-load).
    for (const [i, token] of tokens.entries()) {
      const habit = await api('POST', HABITS_URL, { token, body: { name: `smoke-habit-${randomBytes(6).toString('hex')}`, activityType: 'exercise' } });
      expectEqual(habit.status, 201, 'create habit status');
      const joined = await challengeApi.join(token, challengeId, today);
      expectEqual(joined.status, 201, 'join status');
      members.push({ token, habitId: ((await habit.json()) as { id: string }).id, correlationId: `smoke-challenges-load-${run}-${i}` });
    }
    // Let the joins be processed, so the logs below measure logging, not joining.
    const deadline = Date.now() + 60_000;
    for (;;) {
      const board = await challengeApi.leaderboard(adminToken, challengeId, today);
      const joinedCount = board.body.teams.reduce((sum, t) => sum + (t.participants ?? 0), 0);
      if (board.status === 200 && board.body.teams.length === 2 && (joinedCount === MEMBERS || MEMBERS < 6)) {
        break;
      }
      expect(Date.now() < deadline, 'the joins were not processed within 60 s');
      await sleep(1000);
    }
  });

  const progressMs: number[] = [];
  const badgeMs: number[] = [];
  await ctx.step(`${MEMBERS} logs at once: own progress and first-step each readable within 5 s at p95 (SC-001, SC-002)`, async () => {
    expect(members.length === MEMBERS, 'setup did not finish');
    const results = await Promise.all(
      members.map(async ({ token, habitId, correlationId }) => {
        const response = await api('PUT', `${TRACKING_URL}/habits/${habitId}/entries/${today}`, {
          token,
          body: { status: 'done' },
          correlationId,
          timeoutMs: 30_000,
        });
        await response.arrayBuffer();
        if (response.status !== 201) {
          return { status: response.status, progress: Number.POSITIVE_INFINITY, badge: Number.POSITIVE_INFINITY };
        }
        const logged = performance.now();
        const [progress, badge] = await Promise.all([
          timeUntil(logged, async () => (await challengeApi.progress(token, challengeId)).body.countedDays === 1),
          timeUntil(logged, async () => (await challengeApi.badges(token)).body.badges.some((b) => b.badgeId === 'first-step' && b.earnedOn !== null)),
        ]);
        return { status: 201, progress, badge };
      }),
    );
    const failed = results.filter((r) => r.status !== 201);
    expect(failed.length === 0, `${failed.length} logs failed (statuses: ${failed.map((f) => f.status).join(', ')})`);
    progressMs.push(...results.map((r) => r.progress));
    badgeMs.push(...results.map((r) => r.badge));
    console.log(`challenges-load: progress visible ${summary(progressMs)}`);
    console.log(`challenges-load: first-step visible ${summary(badgeMs)}`);
    expect(p95(progressMs) <= VISIBLE_P95_LIMIT_MS, `progress p95 ${Math.round(p95(progressMs))} ms is over ${VISIBLE_P95_LIMIT_MS} ms`);
    expect(p95(badgeMs) <= VISIBLE_P95_LIMIT_MS, `first-step p95 ${Math.round(p95(badgeMs))} ms is over ${VISIBLE_P95_LIMIT_MS} ms`);
  });

  await ctx.step('every ChallengeProgressUpdated reached the bus within 10 s of its ActivityLogged', async () => {
    expect(progressMs.length === MEMBERS, 'the logs above did not all run');
    const lags: number[] = [];
    for (const { correlationId } of members) {
      const events = await recentEvents(correlationId);
      const logged = events.find((e) => e.detailType === 'ActivityLogged');
      const updated = events.find((e) => e.detailType === 'ChallengeProgressUpdated');
      expect(logged && updated, `${correlationId}: ActivityLogged ${logged ? 'found' : 'missing'}, ChallengeProgressUpdated ${updated ? 'found' : 'missing'}`);
      lags.push(Date.parse(updated.receivedAt) - Date.parse(logged.receivedAt));
    }
    console.log(`challenges-load: ChallengeProgressUpdated bus lag ${summary(lags)}`);
    expect(Math.max(...lags) <= BUS_LIMIT_MS, `a ChallengeProgressUpdated arrived ${Math.max(...lags)} ms after its ActivityLogged`);
  });

  await ctx.step(`with ${LIST_CHALLENGES} challenges, the list follows each filter change within 1 s at p95 (SC-008)`, async () => {
    const types = ['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition'];
    for (let i = 0; i < LIST_CHALLENGES; i++) {
      const start = i % 20;
      const created = await challengeApi.create(adminToken, today, {
        name: `smoke-load-list-${run}-${i}`,
        activityType: types[i % types.length],
        startDate: addDays(today, start),
        endDate: addDays(today, start + 10 + (i % 30)),
        target: 1,
      });
      expectEqual(created.status, 201, 'create challenge status');
    }
    const filters: Array<Record<string, string | string[]>> = [
      { status: ['active', 'upcoming'] },
      { status: ['active'] },
      { status: ['upcoming'] },
      { status: ['active', 'upcoming', 'ended'] },
      ...types.map((activityType) => ({ status: ['active', 'upcoming'], activityType })),
      { status: ['active', 'upcoming'], from: addDays(today, 5), to: addDays(today, 15) },
      { status: ['active', 'upcoming'], joined: 'true' },
      { status: ['active', 'upcoming'], page: '2' },
    ];
    const times: number[] = [];
    for (let round = 0; round < 3; round++) {
      for (const filter of filters) {
        const started = performance.now();
        const listed = await challengeApi.list(members[0]!.token, { today, pageSize: '20', ...filter });
        times.push(performance.now() - started);
        expectEqual(listed.status, 200, 'list status');
      }
    }
    console.log(`challenges-load: list ${summary(times)}`);
    expect(p95(times) <= LIST_P95_LIMIT_MS, `list p95 ${Math.round(p95(times))} ms is over ${LIST_P95_LIMIT_MS} ms`);
  });
});
