// Loki queries for the privacy checks: no personal value may reach the logs (SC-007).
import { expectEqual } from './assert.ts';

const LOKI_URL = process.env.LOKI_URL ?? 'http://loki:3100';

/** Log lines from any service in the last 10 minutes that contain `value`. */
export async function lokiCount(value: string): Promise<number> {
  return (await lokiQuery(`{service_name=~".+"} |= ${JSON.stringify(value)}`)).length;
}

/** One log line with its stream labels and structured metadata (OTLP attributes such as `correlationId`). */
export interface LokiLine {
  line: string;
  labels: Record<string, string>;
}

/**
 * The lines matching a LogQL query over the last 10 minutes. OTLP attributes are structured metadata,
 * so filter on them with `| correlationId="…"` rather than searching the line text.
 */
export async function lokiQuery(query: string, limit = 100): Promise<LokiLine[]> {
  const end = BigInt(Date.now()) * 1_000_000n;
  const start = end - 10n * 60n * 1_000_000_000n;
  const url = `${LOKI_URL}/loki/api/v1/query_range?${new URLSearchParams({
    query,
    start: String(start),
    end: String(end),
    limit: String(limit),
  })}`;
  // Generous: a query over 10 minutes of every service's logs can take a while on a busy machine.
  const response = await fetch(url, { signal: AbortSignal.timeout(30_000) });
  expectEqual(response.status, 200, 'Loki query status');
  const body = (await response.json()) as {
    data: { result: Array<{ stream: Record<string, string>; values: Array<[string, string]> }> };
  };
  return body.data.result.flatMap((stream) => stream.values.map(([, line]) => ({ line, labels: stream.stream })));
}
