// Publishing a consumer's events (FR-007, FR-010, specs/004-event-pipeline-streaks research R4).
// The envelope carries the incoming event's correlation ID and the processing span's traceparent.
// Every outgoing event is checked against its contract before it is stored or sent.
import { randomUUID } from 'node:crypto';
import { PutEventsCommand, type EventBridgeClient } from '@aws-sdk/client-eventbridge';
import { validateEvent, type Envelope, type EventKind } from './envelope.ts';
import type { StoredOutgoingEvent } from './processed-events.ts';

/** An event a consumer wants published, before the module wraps it in an envelope. */
export interface OutgoingEvent<TData = unknown> {
  source: string;
  detailType: string;
  schemaVersion: number;
  data: TData;
}

/** An outgoing event doesn't match its contract. This is a bug in the consumer, not in the input. */
export class InvalidOutgoingEventError extends Error {
  constructor(detailType: string, problems: readonly string[]) {
    super(`Outgoing ${detailType} doesn't match its contract: ${problems.join('; ')}`);
    this.name = 'InvalidOutgoingEventError';
  }
}

/** The bus rejected at least one entry. The redelivery republishes the stored events. */
export class PublishFailedError extends Error {
  readonly errorCode: string;
  readonly failedEventIds: readonly string[];

  constructor(errorCode: string, failedEventIds: readonly string[]) {
    super(`PutEvents failed for ${failedEventIds.length} event(s): ${errorCode}`);
    this.name = 'PublishFailedError';
    this.errorCode = errorCode;
    this.failedEventIds = failedEventIds;
  }
}

/** Wraps `event` in the platform envelope and checks it against `kinds`. */
export function buildOutgoing(
  event: OutgoingEvent,
  kinds: readonly EventKind[],
  incoming: { correlationId: string },
  traceparent: string | undefined,
  now: Date,
): StoredOutgoingEvent {
  const kind = kinds.find(
    (k) => k.source === event.source && k.detailType === event.detailType && k.schemaVersion === event.schemaVersion,
  );
  if (!kind) {
    throw new InvalidOutgoingEventError(event.detailType, ['not declared in the consumer\'s publishes']);
  }
  const envelope: Envelope = {
    eventId: randomUUID(),
    schemaVersion: event.schemaVersion,
    occurredAt: now.toISOString(),
    correlationId: incoming.correlationId,
    ...(traceparent === undefined ? {} : { traceparent }),
    data: event.data,
  };
  const problems = validateEvent(event.source, event.detailType, envelope, kind.schema);
  if (problems.length > 0) {
    throw new InvalidOutgoingEventError(event.detailType, problems);
  }
  return { source: event.source, detailType: event.detailType, detail: JSON.stringify(envelope) };
}

/** The `eventId` inside a stored event's envelope. */
export function outgoingEventId(event: StoredOutgoingEvent): string {
  return (JSON.parse(event.detail) as Envelope).eventId;
}

/** Sends `events` with PutEvents, 10 per call. Throws PublishFailedError if any entry fails. */
export async function publishEvents(
  client: EventBridgeClient,
  eventBusName: string,
  events: readonly StoredOutgoingEvent[],
): Promise<void> {
  for (let i = 0; i < events.length; i += 10) {
    const batch = events.slice(i, i + 10);
    const result = await client.send(
      new PutEventsCommand({
        Entries: batch.map((e) => ({
          EventBusName: eventBusName,
          Source: e.source,
          DetailType: e.detailType,
          Detail: e.detail,
        })),
      }),
    );
    if ((result.FailedEntryCount ?? 0) > 0) {
      const failed: string[] = [];
      let code = 'Unknown';
      (result.Entries ?? []).forEach((entry, index) => {
        const event = batch[index];
        if (entry.ErrorCode && event) {
          failed.push(outgoingEventId(event));
          code = entry.ErrorCode;
        }
      });
      throw new PublishFailedError(code, failed);
    }
  }
}
