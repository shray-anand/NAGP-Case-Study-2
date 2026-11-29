// Loki queries for the privacy checks: no personal value may reach the logs (SC-007).
import { expectEqual } from './assert.ts';

const LOKI_URL = process.env.LOKI_URL ?? 'http://loki:3100';

/** Log lines from any service in the last 10 minutes that contain `value`. */
export async function lokiCount(value: string): Promise<number> {
  const end = BigInt(Date.now()) * 1_000_000n;
  const start = end - 10n * 60n * 1_000_000_000n;
  const query = `{service_name=~".+"} |= ${JSON.stringify(value)}`;
  const url = `${LOKI_URL}/loki/api/v1/query_range?${new URLSearchParams({
    query,
    start: String(start),
    end: String(end),
    limit: '100',
  })}`;
  const response = await fetch(url, { signal: AbortSignal.timeout(10_000) });
  expectEqual(response.status, 200, 'Loki query status');
  const body = (await response.json()) as { data: { result: Array<{ values: unknown[] }> } };
  return body.data.result.reduce((n, stream) => n + stream.values.length, 0);
}
