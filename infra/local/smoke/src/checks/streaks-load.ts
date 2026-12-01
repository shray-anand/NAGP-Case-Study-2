// 10 members log today at once (specs/004-event-pipeline-streaks SC-001 and SC-004, task T061):
// every StreakUpdated reaches the bus within 10 s of its ActivityLogged, and the updated streak is
// readable within 5 s of the log in at least 95% of cases. Named-only, never in `all`.
// 10, not 50: DynamoDB Local serves only about 8-16 writes a second, so the 50-member target is for
// AWS (slice 9). Set STREAKS_LOAD_MEMBERS to try another number (research R17).
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, ensureSmokeTeam, registerSmokeUser, signIn } from '../identity-client.ts';
import { readStreak } from '../streak-client.ts';

// Empty or unset means the default. Compose passes it from the host shell (`smoke` in compose.yaml).
const CONCURRENCY = Number(process.env.STREAKS_LOAD_MEMBERS?.trim() || 10);
const SETUP_BATCH = 10;
const BUS_LIMIT_MS = 10_000;
const VISIBLE_P95_LIMIT_MS = 5_000;

register('streaks-load', async (ctx) => {
  if (!Number.isInteger(CONCURRENCY) || CONCURRENCY < 1) {
    await ctx.step('STREAKS_LOAD_MEMBERS is a whole number from 1', async () => {
      expect(false, `STREAKS_LOAD_MEMBERS is "${process.env.STREAKS_LOAD_MEMBERS}"`);
    });
    return;
  }
  const run = randomBytes(4).toString('hex');
  const members: Array<{ token: string; habitId: string; correlationId: string }> = [];

  await ctx.step(`${CONCURRENCY} members register and each creates a habit`, async () => {
    const teamId = await ensureSmokeTeam(await signIn(ADMIN_EMAIL, await adminPassword()));
    const tokens: string[] = [];
    for (let start = 0; start < CONCURRENCY; start += SETUP_BATCH) {
      const batch = await Promise.all(
        Array.from({ length: Math.min(SETUP_BATCH, CONCURRENCY - start) }, async () => (await registerSmokeUser(teamId, 'Smoke Load')).token),
      );
      tokens.push(...batch);
    }
    // One habit at a time: concurrent habit creation can fail on a Postgres serialization conflict
    // (40001) that Habit doesn't absorb (specs/004-event-pipeline-streaks research R17). That is
    // setup, not what this check measures.
    for (const [i, token] of tokens.entries()) {
      const created = await api('POST', HABITS_URL, {
        token,
        body: { name: `smoke-habit-${randomBytes(6).toString('hex')}`, activityType: 'hydration' },
      });
      expectEqual(created.status, 201, 'create habit status');
      members.push({
        token,
        habitId: ((await created.json()) as { id: string }).id,
        correlationId: `smoke-streaks-load-${run}-${i}`,
      });
    }
  });

  const visibleAfter: number[] = [];
  await ctx.step(`${CONCURRENCY} logs at once: each streak readable within 5 s in 95% of cases (SC-001)`, async () => {
    expect(members.length === CONCURRENCY, 'setup did not finish');
    const today = utcToday();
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
          return { status: response.status, ms: Number.POSITIVE_INFINITY };
        }
        const logged = performance.now();
        const deadline = logged + 30_000;
        while (performance.now() < deadline) {
          const streak = await readStreak(token, habitId, today);
          if (streak.currentStreak === 1) {
            return { status: 201, ms: performance.now() - logged };
          }
          // Once a second, as the app does (watchStreak, clarification Q4). Faster polling by 50 clients
          // floods single-writer DynamoDB Local and measures the poller, not the pipeline.
          await sleep(1000);
        }
        return { status: 201, ms: Number.POSITIVE_INFINITY };
      }),
    );
    const failed = results.filter((r) => r.status !== 201);
    expect(failed.length === 0, `${failed.length} logs failed (statuses: ${failed.map((f) => f.status).join(', ')})`);
    visibleAfter.push(...results.map((r) => r.ms));
    const sorted = [...visibleAfter].sort((a, b) => a - b);
    const p95 = sorted[Math.ceil(sorted.length * 0.95) - 1]!;
    console.log(`streaks-load: visible p50 ${Math.round(sorted[Math.floor(sorted.length / 2)]!)} ms, p95 ${Math.round(p95)} ms, max ${Math.round(sorted.at(-1)!)} ms`);
    expect(p95 <= VISIBLE_P95_LIMIT_MS, `p95 ${Math.round(p95)} ms is over ${VISIBLE_P95_LIMIT_MS} ms`);
  });

  await ctx.step(`every StreakUpdated reached the bus within 10 s of its ActivityLogged (SC-004)`, async () => {
    expect(members.length === CONCURRENCY && visibleAfter.length === CONCURRENCY, 'the logs above did not all run');
    const lags: number[] = [];
    for (const { correlationId } of members) {
      const events = await recentEvents(correlationId);
      const logged = events.find((e) => e.detailType === 'ActivityLogged');
      const updated = events.find((e) => e.detailType === 'StreakUpdated');
      expect(logged && updated, `${correlationId}: ActivityLogged ${logged ? 'found' : 'missing'}, StreakUpdated ${updated ? 'found' : 'missing'}`);
      lags.push(Date.parse(updated.receivedAt) - Date.parse(logged.receivedAt));
    }
    const max = Math.max(...lags);
    console.log(`streaks-load: bus lag max ${max} ms`);
    expect(max <= BUS_LIMIT_MS, `a StreakUpdated arrived ${max} ms after its ActivityLogged`);
  });
});
