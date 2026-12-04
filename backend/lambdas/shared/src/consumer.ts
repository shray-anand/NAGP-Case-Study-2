// createConsumer: the shared pipeline every event consumer runs (FR-008 to FR-011,
// specs/004-event-pipeline-streaks contracts/consumer-module.md, research R4 and R5).
//   1. Check the event. Invalid → dead-letter it without retries and resolve (system design D22).
//   2. Already processed? Finish publishing what's unsent, and stop (D21).
//   3. Process, then commit the consumer's writes and the processed-event record in one transaction.
//      A result with no writes and nothing to publish commits nothing: no transaction and no record
//      (specs/005-challenges-leaderboards-badges contracts/consumer-module.md, research R12).
//   4. Publish the outgoing events, then mark the record sent.
// Any other failure rejects, so the platform retries and then dead-letters.
import { randomUUID } from 'node:crypto';
import { DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { EventBridgeClient } from '@aws-sdk/client-eventbridge';
import { DynamoDBDocumentClient, TransactWriteCommand } from '@aws-sdk/lib-dynamodb';
import { SQSClient } from '@aws-sdk/client-sqs';
import { readConsumerSettings, type ConsumerSettings } from './config.ts';
import { INVALID_EVENT_ERROR_CODE, sendToDeadLetterQueue } from './dead-letter.ts';
import { createEventChecker, type EventKind, type IncomingEvent } from './envelope.ts';
import { createLogger, type Logger } from './logger.ts';
import {
  getProcessedEvent,
  markSent,
  processedEventItem,
  type ProcessedEventRecord,
  type ProcessingOutcome,
  type StoredOutgoingEvent,
} from './processed-events.ts';
import { buildOutgoing, outgoingEventId, PublishFailedError, publishEvents, type OutgoingEvent } from './publisher.ts';
import { startWorkSpan, type WorkSpan } from './tracing.ts';

/** How often `process` may run for one delivery when concurrent changes cancel the transaction. */
export const MAX_PROCESS_ATTEMPTS = 3;

/** One write in the consumer's transaction, in the document client's TransactWriteItems shape. */
export type TransactWrite = NonNullable<ConstructorParameters<typeof TransactWriteCommand>[0]['TransactItems']>[number];

export interface ProcessContext {
  /** The consumer's DynamoDB document client. */
  db: DynamoDBDocumentClient;
  /** The consumer's own table. */
  tableName: string;
  /** A logger for this event. Never log `data` values (data-model.md section 9). */
  logger: Logger;
  now(): Date;
}

export interface ProcessResult {
  /**
   * The state changes, each with a condition that detects a concurrent change. Return no writes and
   * no events only when the event changes nothing given the current state ('stale' or 'unchanged'):
   * then nothing is committed, and a redelivery runs `process` again.
   */
  writes: TransactWrite[];
  /** The events this change publishes. */
  publish: OutgoingEvent[];
  outcome: ProcessingOutcome;
  /**
   * Runs once, right after the attempt that commits `writes`, before publishing. For log entries
   * that must count committed changes only (specs/005-challenges-leaderboards-badges data-model.md
   * section 16). Not called for an empty result.
   */
  committed?: () => void;
}

export interface ConsumerDefinition<TData> {
  /** The function name, for example `streak-processor`. */
  name: string;
  /** The events this consumer handles. Anything else is dead-lettered as `InvalidEvent`. */
  accepts: readonly EventKind[];
  /** The events this consumer may publish, with their schemas. */
  publishes?: readonly EventKind[];
  /** Reads what it needs and returns the writes and events. Must not write or publish itself. */
  process(event: IncomingEvent<TData>, context: ProcessContext): Promise<ProcessResult>;
}

/** The parts of a Lambda context the module reads. */
export interface InvocationContext {
  awsRequestId?: string;
}

export type ConsumerHandler = (event: unknown, context?: InvocationContext) => Promise<void>;

/** Replaceable dependencies, for tests. Real clients are created on first use otherwise. */
export interface ConsumerDependencies {
  db?: DynamoDBDocumentClient;
  events?: EventBridgeClient;
  sqs?: SQSClient;
  settings?: ConsumerSettings;
  now?: () => Date;
  /** Waits between attempts after a conflict. Defaults to 50–150 ms. */
  conflictDelay?: (attempt: number) => Promise<void>;
}

interface Runtime {
  db: DynamoDBDocumentClient;
  events: EventBridgeClient;
  sqs: SQSClient;
  settings: ConsumerSettings;
  now: () => Date;
  conflictDelay: (attempt: number) => Promise<void>;
}

const defaultConflictDelay = (): Promise<void> =>
  new Promise((resolve) => setTimeout(resolve, 50 + Math.floor(Math.random() * 100)));

function isTransactionCanceled(error: unknown): error is Error & { CancellationReasons?: Array<{ Code?: string }> } {
  return error instanceof Error && error.name === 'TransactionCanceledException';
}

function errorName(error: unknown): string {
  return error instanceof Error ? error.name : 'Error';
}

/** Creates the Lambda handler for `definition`. */
export function createConsumer<TData>(
  definition: ConsumerDefinition<TData>,
  dependencies: ConsumerDependencies = {},
): ConsumerHandler {
  const check = createEventChecker<TData>(definition.accepts);
  const publishes = definition.publishes ?? [];
  const baseLogger = createLogger(definition.name);
  let runtime: Runtime | undefined;

  // Settings and clients are read on first use, so a host can set the environment after import.
  function getRuntime(): Runtime {
    if (!runtime) {
      runtime = {
        db:
          dependencies.db ??
          DynamoDBDocumentClient.from(new DynamoDBClient({}), { marshallOptions: { removeUndefinedValues: true } }),
        events: dependencies.events ?? new EventBridgeClient({}),
        sqs: dependencies.sqs ?? new SQSClient({}),
        settings: dependencies.settings ?? readConsumerSettings(definition.name),
        now: dependencies.now ?? (() => new Date()),
        conflictDelay: dependencies.conflictDelay ?? defaultConflictDelay,
      };
    }
    return runtime;
  }

  async function publishAndMark(rt: Runtime, eventId: string, outgoing: readonly StoredOutgoingEvent[], logger: Logger): Promise<void> {
    if (outgoing.length === 0) {
      return;
    }
    try {
      await publishEvents(rt.events, rt.settings.eventBusName, outgoing);
    } catch (error) {
      const failed = error instanceof PublishFailedError ? error.failedEventIds : outgoing.map(outgoingEventId);
      for (const outgoingId of failed) {
        logger.log('Warning', `Publishing outgoing event ${outgoingId} failed`, {
          eventName: 'event_publish_failed',
          outgoingEventId: outgoingId,
          errorCode: error instanceof PublishFailedError ? error.errorCode : errorName(error),
        });
      }
      throw error;
    }
    await markSent(rt.db, rt.settings.tableName, definition.name, eventId, rt.now());
  }

  async function finishProcessed(rt: Runtime, record: ProcessedEventRecord, logger: Logger): Promise<void> {
    const unsent = record.sentAt === undefined && record.outgoing.length > 0;
    if (unsent) {
      await publishAndMark(rt, record.eventId, record.outgoing, logger);
    }
    logger.log('Information', unsent ? 'Event already processed; republished its events' : 'Event already processed', {
      eventName: 'event_processed',
      outcome: unsent ? 'republished' : 'duplicate',
      published: unsent ? record.outgoing.length : 0,
    });
  }

  async function processNew(rt: Runtime, event: IncomingEvent<TData>, work: WorkSpan, logger: Logger): Promise<void> {
    const context: ProcessContext = { db: rt.db, tableName: rt.settings.tableName, logger, now: rt.now };
    for (let attempt = 1; ; attempt++) {
      const result = await definition.process(event, context);
      if (result.writes.length === 0 && result.publish.length === 0) {
        // Nothing changes, so nothing is recorded: state only moves forward, so a redelivery is
        // again empty, or applies what is then due exactly once (research R12).
        logger.log('Information', `Processed ${event.detailType}; nothing to change`, {
          eventName: 'event_processed',
          outcome: result.outcome,
          published: 0,
        });
        return;
      }
      const now = rt.now();
      const outgoing = result.publish.map((e) => buildOutgoing(e, publishes, event, work.traceparent, now));
      const record = processedEventItem({
        consumer: definition.name,
        eventId: event.eventId,
        processedAt: now,
        outcome: result.outcome,
        outgoing,
      });
      try {
        await rt.db.send(
          new TransactWriteCommand({
            TransactItems: [
              ...result.writes,
              { Put: { TableName: rt.settings.tableName, Item: record, ConditionExpression: 'attribute_not_exists(pk)' } },
            ],
          }),
        );
      } catch (error) {
        if (!isTransactionCanceled(error)) {
          throw error;
        }
        const reasons = error.CancellationReasons ?? [];
        if (reasons[result.writes.length]?.Code === 'ConditionalCheckFailed') {
          // Another copy of this event committed first: finish it as a redelivery.
          const existing = await getProcessedEvent(rt.db, rt.settings.tableName, definition.name, event.eventId);
          if (existing) {
            await finishProcessed(rt, existing, logger);
            return;
          }
        }
        const conflict = reasons.some((r) => r.Code === 'ConditionalCheckFailed' || r.Code === 'TransactionConflict');
        if (!conflict || attempt >= MAX_PROCESS_ATTEMPTS) {
          throw error;
        }
        logger.log('Information', `A concurrent change cancelled attempt ${attempt}; processing again`, {
          eventName: 'consumer_conflict_retry',
          attempt,
        });
        await rt.conflictDelay(attempt);
        continue;
      }

      result.committed?.();
      await publishAndMark(rt, event.eventId, outgoing, logger);
      logger.log('Information', `Processed ${event.detailType}`, {
        eventName: 'event_processed',
        outcome: result.outcome,
        published: outgoing.length,
      });
      return;
    }
  }

  return async (rawEvent, invocation = {}) => {
    const rt = getRuntime();
    const checked = check(rawEvent);
    if (!checked.ok) {
      const logger = baseLogger.child({
        eventId: checked.eventId,
        detailType: checked.detailType,
        correlationId: checked.correlationId,
      });
      logger.log('Warning', `Event rejected: ${checked.problem}`, { eventName: 'event_rejected', reason: checked.problem });
      try {
        await sendToDeadLetterQueue(rt.sqs, rt.settings.deadLetterQueueUrl, rawEvent, {
          requestId: invocation.awsRequestId ?? randomUUID(),
          errorCode: INVALID_EVENT_ERROR_CODE,
          errorMessage: checked.problem,
        });
      } catch (error) {
        logger.log('Error', 'Sending the rejected event to the dead-letter queue failed', {
          eventName: 'dead_letter_send_failed',
          function: definition.name,
          errorCode: errorName(error),
        });
        throw error;
      }
      return;
    }

    const event = checked.event;
    // The tracer is named after the consumer, so a host can give its spans the right service.name.
    const work = startWorkSpan(definition.name, `process ${event.detailType}`, event.traceparent, {
      'messaging.system': 'aws_eventbridge',
      'messaging.operation.type': 'process',
      'messaging.destination.name': event.detailType,
      'messaging.message.id': event.eventId,
      'teampulse.consumer': definition.name,
    });
    const logger = baseLogger.child({
      eventId: event.eventId,
      detailType: event.detailType,
      correlationId: event.correlationId,
      traceId: work.traceId,
      spanId: work.spanId,
    });

    try {
      await work.run(async () => {
        const existing = await getProcessedEvent(rt.db, rt.settings.tableName, definition.name, event.eventId);
        if (existing) {
          await finishProcessed(rt, existing, logger);
          return;
        }
        await processNew(rt, event, work, logger);
      });
      work.end();
    } catch (error) {
      work.end(error);
      throw error;
    }
  };
}
