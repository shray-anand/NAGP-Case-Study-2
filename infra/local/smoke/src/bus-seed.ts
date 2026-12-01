// Seeds past days on the local bus (specs/004-event-pipeline-streaks spec Assumptions, "Past days in
// checks and demos are seeded on the bus"). Slice 4's logging window accepts no day before the day
// before a habit was created, so a fresh habit can't have a 3-day history through Tracking's API.
// These are exactly the ActivityLogged events Tracking would publish (contracts/events/
// activity-logged.schema.json), sent straight to the dispatcher, for the member's own habit.
import { randomUUID } from 'node:crypto';
import { expectEqual } from './assert.ts';

const DISPATCHER_URL = process.env.DISPATCHER_URL ?? 'http://event-dispatcher:8080';

export interface SeedInput {
  userId: string;
  teamId: string;
  habitId: string;
  activityType: string;
  /** `YYYY-MM-DD`. */
  activityDate: string;
  status: 'done' | 'missed';
  previousStatus?: 'done' | 'missed' | null;
  /** When the change happened. Defaults to now. */
  occurredAt?: string;
  /** Reuse an earlier seed's event ID to deliver it again. */
  eventId?: string;
  /** Defaults to a fresh `smoke-seed-…` ID. */
  correlationId?: string;
}

export interface Seeded {
  eventId: string;
  correlationId: string;
  occurredAt: string;
}

/** Publishes one ActivityLogged through the dispatcher's PutEvents. */
export async function seedActivityLogged(input: SeedInput): Promise<Seeded> {
  const seeded: Seeded = {
    eventId: input.eventId ?? randomUUID(),
    correlationId: input.correlationId ?? `smoke-seed-${randomUUID().slice(0, 8)}`,
    occurredAt: input.occurredAt ?? new Date().toISOString(),
  };
  const detail = {
    eventId: seeded.eventId,
    schemaVersion: 1,
    occurredAt: seeded.occurredAt,
    correlationId: seeded.correlationId,
    data: {
      activityId: randomUUID(),
      habitId: input.habitId,
      userId: input.userId,
      teamId: input.teamId,
      activityType: input.activityType,
      status: input.status,
      previousStatus: input.previousStatus ?? null,
      activityDate: input.activityDate,
    },
  };
  const response = await putEvents([
    { Source: 'teampulse.tracking', DetailType: 'ActivityLogged', EventBusName: 'teampulse', Detail: JSON.stringify(detail) },
  ]);
  expectEqual(response.FailedEntryCount, 0, 'seeded entries the bus rejected');
  return seeded;
}

/** Sends raw PutEvents entries to the dispatcher. */
export async function putEvents(entries: unknown[]): Promise<{ FailedEntryCount: number }> {
  const response = await fetch(`${DISPATCHER_URL}/`, {
    method: 'POST',
    headers: { 'X-Amz-Target': 'AWSEvents.PutEvents', 'Content-Type': 'application/x-amz-json-1.1' },
    body: JSON.stringify({ Entries: entries }),
    signal: AbortSignal.timeout(5000),
  });
  expectEqual(response.status, 200, 'PutEvents status');
  return (await response.json()) as { FailedEntryCount: number };
}

/** One message from GET /_local/dead-letters. */
export interface DeadLetter {
  messageId: string;
  errorCode: string | null;
  errorMessage: string | null;
  eventId: string | null;
  detailType: string | null;
  correlationId: string | null;
  event: unknown;
}

/** The function's dead-letter queue, peeked without removing anything. */
export async function deadLetters(functionName = 'streak-processor'): Promise<DeadLetter[]> {
  const response = await fetch(`${DISPATCHER_URL}/_local/dead-letters?${new URLSearchParams({ function: functionName })}`, {
    signal: AbortSignal.timeout(10_000),
  });
  expectEqual(response.status, 200, 'GET /_local/dead-letters status');
  return ((await response.json()) as { messages: DeadLetter[] }).messages;
}
