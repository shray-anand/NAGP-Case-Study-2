// Habit and Event Tracking calls through the gateway, and the dispatcher's local inspection endpoint
// (specs/003-habits-activity-logging contracts/dispatcher-local-events.md), shared by the habits checks.
import { GATEWAY_URL, expect, sleep } from './assert.ts';

export const HABITS_URL = `${GATEWAY_URL}/api/habits`;
export const TRACKING_URL = `${GATEWAY_URL}/api/tracking`;
const DISPATCHER_URL = process.env.DISPATCHER_URL ?? 'http://event-dispatcher:8080';

/** Sends a JSON request with a bearer token, and a correlation ID when given. */
export async function api(
  method: 'GET' | 'POST' | 'PUT',
  url: string,
  options: { token: string; body?: unknown; correlationId?: string; timeoutMs?: number },
): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json', Authorization: `Bearer ${options.token}` };
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  if (options.correlationId) {
    headers['X-Correlation-ID'] = options.correlationId;
  }
  return fetch(url, {
    method,
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    signal: AbortSignal.timeout(options.timeoutMs ?? 10_000),
  });
}

/** The UTC date as YYYY-MM-DD: inside the service's logging window wherever the stack runs. */
export function utcToday(): string {
  return new Date().toISOString().slice(0, 10);
}

/** One entry the dispatcher accepted. */
export interface ReceivedEvent {
  receivedAt: string;
  source: string;
  detailType: string;
  rules: string[];
  detail: { eventId: string; correlationId: string; schemaVersion: number; data: Record<string, unknown> };
}

/** The events the dispatcher accepted for `correlationId`, newest first. */
export async function recentEvents(correlationId: string): Promise<ReceivedEvent[]> {
  const response = await fetch(`${DISPATCHER_URL}/_local/events?${new URLSearchParams({ correlationId, limit: '500' })}`, {
    signal: AbortSignal.timeout(5000),
  });
  expect(response.status === 200, `GET /_local/events answered ${response.status}`);
  return ((await response.json()) as { events: ReceivedEvent[] }).events;
}

/** Waits up to `timeoutMs` (SC-004: 10 s) for an event of `detailType` with `correlationId`. */
export async function waitForEvent(correlationId: string, detailType: string, timeoutMs = 10_000): Promise<ReceivedEvent> {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const event = (await recentEvents(correlationId)).find((e) => e.detailType === detailType);
    if (event) {
      return event;
    }
    expect(Date.now() < deadline, `no ${detailType} for ${correlationId} reached the bus within ${timeoutMs / 1000} s`);
    await sleep(250);
  }
}
