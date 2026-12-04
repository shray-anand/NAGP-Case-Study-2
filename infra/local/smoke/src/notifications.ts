// Notification entries and the dispatcher's schedule run, for the notifications checks
// (specs/007-notifications-reminders tasks T032, contracts/notification-delivery.md,
// contracts/queue-delivery.md). Entries are read from Loki under their own label and each is checked
// against contracts/notifications/notification-entry.schema.json.
import { CheckError, expect, expectEqual, sleep } from './assert.ts';
import type { DeadLetter } from './bus-seed.ts';
import { checkJson, loadContractSchema } from './event-schema.ts';
import { lokiQuery } from './loki.ts';

const DISPATCHER_URL = process.env.DISPATCHER_URL ?? 'http://event-dispatcher:8080';

/** The entries' own label (research R9, D27). */
export const NOTIFICATIONS_STREAM = '{teampulse_log_stream="notifications"}';

/** One delivered notification (contracts/notifications/notification-entry.schema.json). */
export interface NotificationEntry {
  schemaVersion: number;
  notificationId: string;
  kind: 'reminder' | 'streak-milestone' | 'badge-awarded' | 'challenge-joined' | 'team-milestone';
  userId: string;
  about: string;
  details: Record<string, unknown>;
  deliveredAt: string;
  eventId: string;
  correlationId: string;
  traceId?: string;
}

/** Filters on the entries' structured metadata, and on `about` after parsing. */
export interface EntryFilter {
  userId?: string;
  kind?: NotificationEntry['kind'];
  correlationId?: string;
  notificationId?: string;
  about?: string;
}

let entrySchema: ReturnType<typeof loadContractSchema> | undefined;

/** The LogQL query for `filter`: the label, then one structured-metadata filter per field. */
export function entryQuery(filter: EntryFilter): string {
  const parts = [NOTIFICATIONS_STREAM];
  for (const key of ['userId', 'kind', 'correlationId', 'notificationId'] as const) {
    const value = filter[key];
    if (value !== undefined) {
      parts.push(`${key}=${JSON.stringify(value)}`);
    }
  }
  return parts.join(' | ');
}

/**
 * The entries of the last 10 minutes matching `filter`, oldest first. Every entry read must match
 * the entry schema (FR-020), or the check fails.
 */
export async function notificationEntries(filter: EntryFilter = {}): Promise<NotificationEntry[]> {
  entrySchema ??= loadContractSchema('notifications/notification-entry');
  const lines = await lokiQuery(entryQuery(filter), 1000);
  const entries: NotificationEntry[] = [];
  for (const { line } of lines) {
    let entry: unknown;
    try {
      entry = JSON.parse(line);
    } catch {
      throw new CheckError(`a notification entry isn't JSON: ${line.slice(0, 80)}`);
    }
    const problems = checkJson(entrySchema, entry);
    expect(problems.length === 0, `a notification entry breaks the entry schema: ${problems.join('; ')}`);
    entries.push(entry as NotificationEntry);
  }
  return entries
    .filter((e) => filter.about === undefined || e.about === filter.about)
    .sort((a, b) => a.deliveredAt.localeCompare(b.deliveredAt));
}

/**
 * Polls until at least `count` entries match `filter`, then returns them. With `settleMs`, waits that
 * long more and reads again, so a check can assert that no extra entry follows.
 */
export async function waitForEntries(
  filter: EntryFilter,
  count: number,
  options: { timeoutMs?: number; settleMs?: number; what?: string } = {},
): Promise<NotificationEntry[]> {
  const timeoutMs = options.timeoutMs ?? 15_000;
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const entries = await notificationEntries(filter);
    if (entries.length >= count) {
      if (options.settleMs === undefined) {
        return entries;
      }
      await sleep(options.settleMs);
      return notificationEntries(filter);
    }
    expect(
      Date.now() < deadline,
      `${options.what ?? 'notification entries'}: ${entries.length} of ${count} within ${timeoutMs / 1000} s`,
    );
    await sleep(500);
  }
}

/** The 202 body of a schedule run. */
export interface ScheduleRun {
  schedule: string;
  queue: string;
  eventId: string;
  correlationId: string;
  scheduledAt: string;
}

/** Runs a schedule now for `date` (`YYYY-MM-DD`) through POST /_local/schedules/{name}/run. */
export async function runSchedule(name: string, date: string, correlationId: string): Promise<ScheduleRun> {
  const response = await fetch(
    `${DISPATCHER_URL}/_local/schedules/${encodeURIComponent(name)}/run?${new URLSearchParams({ date, correlationId })}`,
    { method: 'POST', signal: AbortSignal.timeout(10_000) },
  );
  expectEqual(response.status, 202, `POST /_local/schedules/${name}/run status`);
  return (await response.json()) as ScheduleRun;
}

/** A queue's dead-letter queue (`notification`), peeked without removing anything. */
export async function queueDeadLetters(queue = 'notification'): Promise<DeadLetter[]> {
  const response = await fetch(`${DISPATCHER_URL}/_local/dead-letters?${new URLSearchParams({ queue })}`, {
    signal: AbortSignal.timeout(10_000),
  });
  expectEqual(response.status, 200, 'GET /_local/dead-letters?queue status');
  return ((await response.json()) as { messages: DeadLetter[] }).messages;
}

/**
 * Waits until the worker has logged `event_processed` for at least `count` events with
 * `correlationId`: the reminder projection is up to date before a run reads it. Only
 * `event_processed` carries an `outcome`.
 */
export async function waitForProcessed(correlationId: string, count: number, timeoutMs = 30_000): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const processed = await processedCount(correlationId);
    if (processed >= count) {
      return;
    }
    expect(Date.now() < deadline, `the worker processed ${processed} of ${count} events for ${correlationId} within ${timeoutMs / 1000} s`);
    await sleep(1000);
  }
}

/** How many `event_processed` entries the worker logged for events with `correlationId`. */
export async function processedCount(correlationId: string): Promise<number> {
  const query = `{service_name="notification"} | correlationId=${JSON.stringify(correlationId)} | outcome!=""`;
  return (await lokiQuery(query, 1000)).length;
}
