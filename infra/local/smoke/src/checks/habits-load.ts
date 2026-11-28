// 50 members log today at once (SC-003): 95% must finish within 2 s, including Tracking's call to
// Habit with each member's own token. Named-only, never in `all`.
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual } from '../assert.ts';
import { HABITS_URL, TRACKING_URL, api, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, ensureSmokeTeam, registerSmokeUser, signIn } from '../identity-client.ts';

const CONCURRENCY = 50;
const P95_LIMIT_MS = 2000;
const SETUP_BATCH = 10;

register('habits-load', async (ctx) => {
  const members: Array<{ token: string; habitId: string }> = [];

  await ctx.step(`${CONCURRENCY} members register and each creates a habit`, async () => {
    const teamId = await ensureSmokeTeam(await signIn(ADMIN_EMAIL, await adminPassword()));
    // Registration hashes a password, so set up in batches rather than all at once.
    for (let start = 0; start < CONCURRENCY; start += SETUP_BATCH) {
      const batch = await Promise.all(
        Array.from({ length: Math.min(SETUP_BATCH, CONCURRENCY - start) }, async () => {
          const user = await registerSmokeUser(teamId, 'Smoke Load');
          const created = await api('POST', HABITS_URL, {
            token: user.token,
            body: { name: `smoke-habit-${randomBytes(6).toString('hex')}`, activityType: 'hydration' },
          });
          expectEqual(created.status, 201, 'create habit status');
          return { token: user.token, habitId: ((await created.json()) as { id: string }).id };
        }),
      );
      members.push(...batch);
    }
  });

  await ctx.step(`${CONCURRENCY} day-logs at once: p95 under ${P95_LIMIT_MS} ms`, async () => {
    expect(members.length === CONCURRENCY, 'setup did not finish');
    const today = utcToday();
    const timings = await Promise.all(
      members.map(async ({ token, habitId }) => {
        const started = performance.now();
        const response = await api('PUT', `${TRACKING_URL}/habits/${habitId}/entries/${today}`, {
          token,
          body: { status: 'done' },
          timeoutMs: 30_000,
        });
        await response.arrayBuffer();
        return { ms: performance.now() - started, status: response.status };
      }),
    );

    const failed = timings.filter((t) => t.status !== 201);
    expect(failed.length === 0, `${failed.length} logs failed (statuses: ${failed.map((f) => f.status).join(', ')})`);

    const sorted = timings.map((t) => t.ms).sort((a, b) => a - b);
    const p95 = sorted[Math.ceil(sorted.length * 0.95) - 1]!;
    console.log(`habits-load: p50 ${Math.round(sorted[Math.floor(sorted.length / 2)]!)} ms, p95 ${Math.round(p95)} ms, max ${Math.round(sorted.at(-1)!)} ms`);
    expect(p95 < P95_LIMIT_MS, `p95 ${Math.round(p95)} ms is ${P95_LIMIT_MS} ms or more`);
  });
});
