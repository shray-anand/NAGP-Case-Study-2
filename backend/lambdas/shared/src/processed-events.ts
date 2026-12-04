// The processed-event record (specs/004-event-pipeline-streaks data-model.md section 3, research
// R5, system design D21). One per consumer per event, in the consumer's own table, written in the
// same transaction as the state change. It also holds the events the change publishes until the
// bus accepts them, so a crash between the commit and PutEvents loses nothing.
import { GetCommand, UpdateCommand, type DynamoDBDocumentClient } from '@aws-sdk/lib-dynamodb';

/** How long a record is kept: comfortably longer than any redelivery (6 h Lambda, 24 h EventBridge). */
export const PROCESSED_EVENT_TTL_DAYS = 7;

/**
 * `applied`: the event changed state. `stale`: an older change than the stored one. `unchanged`:
 * valid and current, but nothing to do (specs/005-challenges-leaderboards-badges research R12).
 * Results that change nothing write no record, so only `applied` is ever stored.
 */
export type ProcessingOutcome = 'applied' | 'stale' | 'unchanged';

/** One event to publish, ready for PutEvents. `detail` is the full envelope as JSON. */
export interface StoredOutgoingEvent {
  source: string;
  detailType: string;
  detail: string;
}

/** The record as stored (data-model.md section 3 `ProcessedEvent`). */
export interface ProcessedEventRecord {
  pk: string;
  sk: string;
  consumer: string;
  eventId: string;
  processedAt: string;
  outcome: ProcessingOutcome;
  outgoing: StoredOutgoingEvent[];
  sentAt?: string;
  expiresAt: number;
}

/** `ProcessedEvent.sk`: the same for every record. */
export const PROCESSED_EVENT_SORT_KEY = 'PROCESSED';

/** `ProcessedEvent.pk` and `ProcessedEvent.sk` for one consumer and event. */
export function processedEventKey(consumer: string, eventId: string): { pk: string; sk: string } {
  return { pk: `PROCESSED#${consumer}#${eventId}`, sk: PROCESSED_EVENT_SORT_KEY };
}

/**
 * Builds the record for a newly processed event. A record with nothing to publish is created with
 * `sentAt` set, so a redelivery has nothing to finish.
 */
export function processedEventItem(input: {
  consumer: string;
  eventId: string;
  processedAt: Date;
  outcome: ProcessingOutcome;
  outgoing: readonly StoredOutgoingEvent[];
}): ProcessedEventRecord {
  const processedAt = input.processedAt.toISOString();
  const record: ProcessedEventRecord = {
    ...processedEventKey(input.consumer, input.eventId),
    consumer: input.consumer,
    eventId: input.eventId,
    processedAt,
    outcome: input.outcome,
    outgoing: [...input.outgoing],
    expiresAt: Math.floor(input.processedAt.getTime() / 1000) + PROCESSED_EVENT_TTL_DAYS * 24 * 60 * 60,
  };
  if (record.outgoing.length === 0) {
    record.sentAt = processedAt;
  }
  return record;
}

/** Reads a record with a consistent read. `undefined` when the event hasn't been processed. */
export async function getProcessedEvent(
  db: DynamoDBDocumentClient,
  tableName: string,
  consumer: string,
  eventId: string,
): Promise<ProcessedEventRecord | undefined> {
  const result = await db.send(
    new GetCommand({ TableName: tableName, Key: processedEventKey(consumer, eventId), ConsistentRead: true }),
  );
  return result.Item as ProcessedEventRecord | undefined;
}

/** Sets `sentAt` once the bus has accepted every outgoing event. */
export async function markSent(
  db: DynamoDBDocumentClient,
  tableName: string,
  consumer: string,
  eventId: string,
  sentAt: Date,
): Promise<void> {
  await db.send(
    new UpdateCommand({
      TableName: tableName,
      Key: processedEventKey(consumer, eventId),
      UpdateExpression: 'SET sentAt = :sentAt',
      ConditionExpression: 'attribute_exists(pk)',
      ExpressionAttributeValues: { ':sentAt': sentAt.toISOString() },
    }),
  );
}
