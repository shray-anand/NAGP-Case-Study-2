// 50 administrator sign-ins at once (SC-003): 95% must finish within 2 s. Named-only, never in `all`.
import { register } from '../registry.ts';
import { expect } from '../assert.ts';
import { ADMIN_EMAIL, adminPassword, call } from '../identity-client.ts';

const CONCURRENCY = 50;
const P95_LIMIT_MS = 2000;

register('signin-load', async (ctx) => {
  const password = await adminPassword();

  await ctx.step(`${CONCURRENCY} sign-ins at once: p95 under ${P95_LIMIT_MS} ms`, async () => {
    const timings = await Promise.all(
      Array.from({ length: CONCURRENCY }, async () => {
        const started = performance.now();
        const response = await call('POST', '/sessions', {
          body: { email: ADMIN_EMAIL, password },
          timeoutMs: 30_000,
        });
        await response.arrayBuffer();
        return { ms: performance.now() - started, status: response.status };
      }),
    );

    const failed = timings.filter((t) => t.status !== 200);
    expect(failed.length === 0, `${failed.length} sign-ins failed (statuses: ${failed.map((f) => f.status).join(', ')})`);

    const sorted = timings.map((t) => t.ms).sort((a, b) => a - b);
    const p95 = sorted[Math.ceil(sorted.length * 0.95) - 1]!;
    console.log(`signin-load: p50 ${Math.round(sorted[Math.floor(sorted.length / 2)]!)} ms, p95 ${Math.round(p95)} ms, max ${Math.round(sorted.at(-1)!)} ms`);
    expect(p95 <= P95_LIMIT_MS, `p95 ${Math.round(p95)} ms is over ${P95_LIMIT_MS} ms`);
  });
});
