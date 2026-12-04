// The shared consumer module (tasks T007, contracts/consumer-module.md, research R4 and R5).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { afterEach, beforeEach, describe, it } from 'node:test';
import activityLoggedSchema from '../../../../contracts/events/activity-logged.schema.json' with { type: 'json' };
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import {
  MAX_PROCESS_ATTEMPTS,
  PROCESSED_EVENT_TTL_DAYS,
  createConsumer,
  processedEventKey,
  setLogSink,
  validateEvent,
  type ConsumerDefinition,
  type LogEntry,
  type ProcessResult,
} from '../src/index.ts';
import { FakeDocumentClient, FakeEventBridge, FakeSqs, transactionCanceled } from './fakes.ts';

const CONSUMER = 'test-consumer';
const TABLE = 'test-table';
const DLQ = 'http://elasticmq:9324/000000000000/test-consumer-dlq';
const NOW = new Date('2026-11-30T10:00:00.000Z');
const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736';
const INCOMING_TRACEPARENT = `00-${TRACE_ID}-00f067aa0ba902b7-01`;

const ACCEPTS = [
  { source: 'teampulse.tracking', detailType: 'ActivityLogged', schemaVersion: 1, schema: activityLoggedSchema },
];
const PUBLISHES = [
  { source: 'teampulse.tracking', detailType: 'StreakUpdated', schemaVersion: 1, schema: streakUpdatedSchema },
];

interface ActivityData {
  activityId: string;
  habitId: string;
  userId: string;
  teamId: string;
  activityType: string;
  status: string;
  previousStatus: string | null;
  activityDate: string;
}

function activityLogged(overrides: { data?: Partial<ActivityData>; detail?: Record<string, unknown> } = {}) {
  const data: ActivityData = {
    activityId: randomUUID(),
    habitId: randomUUID(),
    userId: randomUUID(),
    teamId: randomUUID(),
    activityType: 'hydration',
    status: 'done',
    previousStatus: null,
    activityDate: '2026-11-30',
    ...overrides.data,
  };
  return {
    version: '0',
    id: randomUUID(),
    'detail-type': 'ActivityLogged',
    source: 'teampulse.tracking',
    account: '000000000000',
    time: NOW.toISOString(),
    region: 'us-east-1',
    resources: [],
    detail: {
      eventId: randomUUID(),
      schemaVersion: 1,
      occurredAt: NOW.toISOString(),
      correlationId: 'test-correlation',
      traceparent: INCOMING_TRACEPARENT,
      data,
      ...overrides.detail,
    },
  };
}

/** A consumer that writes one state item per habit and publishes a StreakUpdated each time. */
function definition(process?: ConsumerDefinition<ActivityData>['process']): ConsumerDefinition<ActivityData> {
  return {
    name: CONSUMER,
    accepts: ACCEPTS,
    publishes: PUBLISHES,
    process:
      process ??
      (async (event, ctx): Promise<ProcessResult> => ({
        writes: [
          {
            Put: {
              TableName: ctx.tableName,
              Item: { pk: `STATE#${event.data.habitId}`, sk: event.eventId, status: event.data.status },
            },
          },
        ],
        publish: [
          {
            source: 'teampulse.tracking',
            detailType: 'StreakUpdated',
            schemaVersion: 1,
            data: {
              userId: event.data.userId,
              teamId: event.data.teamId,
              habitId: event.data.habitId,
              currentStreak: 1,
              longestStreak: 1,
            },
          },
        ],
        outcome: 'applied',
      })),
  };
}

describe('createConsumer', () => {
  let db: FakeDocumentClient;
  let bus: FakeEventBridge;
  let sqs: FakeSqs;
  let logs: LogEntry[];

  const handlerFor = (def = definition()) =>
    createConsumer(def, {
      db: db.asClient(),
      events: bus.asClient(),
      sqs: sqs.asClient(),
      settings: { tableName: TABLE, deadLetterQueueUrl: DLQ, eventBusName: 'teampulse' },
      now: () => NOW,
      conflictDelay: async () => {},
    });

  const logsNamed = (name: string) => logs.filter((l) => l.eventName === name);

  beforeEach(() => {
    db = new FakeDocumentClient();
    bus = new FakeEventBridge();
    sqs = new FakeSqs();
    logs = [];
    setLogSink((entry) => logs.push(entry));
  });

  afterEach(() => setLogSink(undefined));

  describe('invalid events are dead-lettered without retries', () => {
    const cases: Array<[string, unknown, RegExp]> = [
      ['not an EventBridge event', { hello: 'world' }, /not an EventBridge event/],
      ['an envelope failing envelope.schema.json', activityLogged({ detail: { correlationId: 'not allowed!' } }), /\/detail\/correlationId must match pattern/],
      ['an unaccepted type', { ...activityLogged(), 'detail-type': 'HabitCreated' }, /is not accepted/],
      ['data failing its schema', activityLogged({ data: { activityType: 'walk' } }), /\/detail\/data\/activityType/],
      ['an unknown schemaVersion', activityLogged({ detail: { schemaVersion: 2 } }), /schemaVersion is not a supported version/],
    ];

    for (const [name, event, reason] of cases) {
      it(`${name}: one InvalidEvent dead letter, event_rejected, and the handler resolves`, async () => {
        await handlerFor()(event, { awsRequestId: 'req-1' });

        assert.equal(sqs.messages.length, 1);
        const message = sqs.messages[0]!;
        assert.equal(message.QueueUrl, DLQ);
        assert.deepEqual(JSON.parse(message.MessageBody), event);
        assert.equal(message.MessageAttributes.ErrorCode?.StringValue, 'InvalidEvent');
        assert.equal(message.MessageAttributes.RequestID?.StringValue, 'req-1');
        assert.match(message.MessageAttributes.ErrorMessage?.StringValue ?? '', reason);
        assert.equal(logsNamed('event_rejected').length, 1);
        assert.equal(db.transactionCount, 0);
        assert.equal(bus.entries.length, 0);
      });
    }

    it('rejects when the dead-letter queue is unreachable, so the platform retries', async () => {
      sqs.failNext = 1;
      await assert.rejects(handlerFor()(activityLogged({ data: { status: 'maybe' } })));
      assert.equal(logsNamed('dead_letter_send_failed').length, 1);
    });

    it('never puts event data values in the reason', async () => {
      const secret = 'Drink water with lemon';
      await handlerFor()(activityLogged({ data: { activityType: secret } }));
      const reason = sqs.messages[0]!.MessageAttributes.ErrorMessage?.StringValue ?? '';
      assert.ok(!reason.includes(secret));
      assert.ok(!JSON.stringify(logs).includes(secret));
    });
  });

  describe('a new event', () => {
    it('commits the writes and the processed-event record together, then publishes and marks it sent', async () => {
      const event = activityLogged();
      await handlerFor()(event);

      assert.equal(db.transactionCount, 1);
      const transact = db.commands.find((c) => c.constructor.name === 'TransactWriteCommand')!;
      const items = transact.input.TransactItems as Array<{ Put: { Item: Record<string, unknown>; ConditionExpression?: string } }>;
      assert.equal(items.length, 2);
      const recordPut = items[1]!.Put;
      assert.equal(recordPut.ConditionExpression, 'attribute_not_exists(pk)');

      const record = db.items.get(`${processedEventKey(CONSUMER, event.detail.eventId).pk}|PROCESSED`)!;
      assert.equal(record.consumer, CONSUMER);
      assert.equal(record.eventId, event.detail.eventId);
      assert.equal(record.processedAt, NOW.toISOString());
      assert.equal(record.outcome, 'applied');
      assert.equal((record.outgoing as unknown[]).length, 1);
      assert.equal(record.expiresAt, NOW.getTime() / 1000 + PROCESSED_EVENT_TTL_DAYS * 86400);
      assert.equal(record.sentAt, NOW.toISOString());

      assert.equal(bus.entries.length, 1);
      const published = bus.entries[0]!;
      assert.equal(published.EventBusName, 'teampulse');
      const envelope = JSON.parse(published.Detail) as Record<string, unknown>;
      assert.deepEqual(validateEvent(published.Source, published.DetailType, envelope, streakUpdatedSchema), []);
      assert.equal(envelope.correlationId, 'test-correlation');
      assert.notEqual(envelope.eventId, event.detail.eventId);
      assert.match(String(envelope.traceparent), new RegExp(`^00-${TRACE_ID}-`));

      const processed = logsNamed('event_processed');
      assert.equal(processed.length, 1);
      assert.equal(processed[0]!.outcome, 'applied');
      assert.equal(processed[0]!.published, 1);
      assert.equal(processed[0]!.traceId, TRACE_ID);
    });

    it('creates a record for writes that publish nothing as already sent', async () => {
      const event = activityLogged();
      await handlerFor(
        definition(async (e, ctx) => ({
          writes: [{ Put: { TableName: ctx.tableName, Item: { pk: `STATE#${e.data.habitId}`, sk: e.eventId } } }],
          publish: [],
          outcome: 'applied',
        })),
      )(event);
      const record = db.items.get(`${processedEventKey(CONSUMER, event.detail.eventId).pk}|PROCESSED`)!;
      assert.equal(record.outcome, 'applied');
      assert.equal(record.sentAt, NOW.toISOString());
      assert.equal(bus.entries.length, 0);
    });
  });

  // specs/005-challenges-leaderboards-badges contracts/consumer-module.md, research R12.
  describe('an empty result commits nothing', () => {
    for (const outcome of ['stale', 'unchanged'] as const) {
      it(`${outcome}: no transaction, no record, nothing published, event_processed logged, and the handler resolves`, async () => {
        const event = activityLogged();
        await handlerFor(definition(async () => ({ writes: [], publish: [], outcome })))(event);

        assert.equal(db.transactionCount, 0);
        assert.equal(db.items.size, 0);
        assert.equal(bus.entries.length, 0);
        const processed = logsNamed('event_processed');
        assert.equal(processed.length, 1);
        assert.equal(processed[0]!.outcome, outcome);
        assert.equal(processed[0]!.published, 0);
      });
    }

    it('a redelivery runs process again and is still empty', async () => {
      const event = activityLogged();
      let calls = 0;
      const handler = handlerFor(
        definition(async () => {
          calls++;
          return { writes: [], publish: [], outcome: 'unchanged' };
        }),
      );
      await handler(event);
      await handler(event);

      assert.equal(calls, 2);
      assert.equal(db.transactionCount, 0);
      assert.equal(db.items.size, 0);
      assert.deepEqual(
        logsNamed('event_processed').map((l) => l.outcome),
        ['unchanged', 'unchanged'],
      );
    });

    it('committed runs once, after the attempt that commits, and never for an empty result', async () => {
      const event = activityLogged();
      db.beforeTransact = (attempt) => {
        if (attempt === 1) {
          throw transactionCanceled([{ Code: 'ConditionalCheckFailed' }, { Code: 'None' }]);
        }
      };
      let committed = 0;
      await handlerFor(
        definition(async (e, ctx) => ({ ...(await definition().process(e, ctx)), committed: () => committed++ })),
      )(event);
      assert.equal(db.transactionCount, 2);
      assert.equal(committed, 1);

      let emptyCommitted = 0;
      await handlerFor(
        definition(async () => ({ writes: [], publish: [], outcome: 'unchanged', committed: () => emptyCommitted++ })),
      )(activityLogged());
      assert.equal(emptyCommitted, 0);
    });

    it('a result with writes still commits them with the record', async () => {
      const event = activityLogged();
      await handlerFor()(event);
      assert.equal(db.transactionCount, 1);
      assert.ok(db.items.get(`${processedEventKey(CONSUMER, event.detail.eventId).pk}|PROCESSED`));
    });
  });

  describe('repeats', () => {
    it('a sent record: no processing, no publish, outcome duplicate', async () => {
      const event = activityLogged();
      let calls = 0;
      const handler = handlerFor(definition(async (e, ctx) => {
        calls++;
        return definition().process(e, ctx);
      }));
      await handler(event);
      await handler(event);

      assert.equal(calls, 1);
      assert.equal(bus.entries.length, 1);
      assert.deepEqual(logsNamed('event_processed').map((l) => l.outcome), ['applied', 'duplicate']);
    });

    it('an unsent record: publishes the stored events with the same eventIds, then marks them sent', async () => {
      const event = activityLogged();
      bus.failNext = 1;
      const handler = handlerFor();
      await assert.rejects(handler(event));
      assert.equal(logsNamed('event_publish_failed').length, 1);
      const key = `${processedEventKey(CONSUMER, event.detail.eventId).pk}|PROCESSED`;
      assert.equal(db.items.get(key)!.sentAt, undefined);
      const stored = (db.items.get(key)!.outgoing as Array<{ detail: string }>)[0]!.detail;

      await handler(event);

      assert.equal(bus.entries.length, 1);
      assert.equal(bus.entries[0]!.Detail, stored);
      assert.equal(db.items.get(key)!.sentAt, NOW.toISOString());
      assert.equal(db.transactionCount, 1);
      assert.equal(logsNamed('event_processed').at(-1)!.outcome, 'republished');
    });

    it('two copies at once: the record condition fails, and the loser finishes as a repeat', async () => {
      const event = activityLogged();
      db.beforeTransact = () => {
        // The other copy commits first, between this copy's read and its commit.
        db.items.set(`${processedEventKey(CONSUMER, event.detail.eventId).pk}|PROCESSED`, {
          ...processedEventKey(CONSUMER, event.detail.eventId),
          eventId: event.detail.eventId,
          outgoing: [],
          sentAt: NOW.toISOString(),
        });
      };
      await handlerFor()(event);
      assert.equal(bus.entries.length, 0);
      assert.equal(logsNamed('event_processed').at(-1)!.outcome, 'duplicate');
    });
  });

  describe('conflicts and failures', () => {
    it('a consumer condition cancels the transaction: process runs again', async () => {
      let calls = 0;
      db.beforeTransact = (attempt) => {
        if (attempt === 1) {
          throw transactionCanceled([{ Code: 'ConditionalCheckFailed' }, { Code: 'None' }]);
        }
      };
      const handler = handlerFor(definition(async (e, ctx) => {
        calls++;
        return definition().process(e, ctx);
      }));
      await handler(activityLogged());
      assert.equal(calls, 2);
      assert.equal(logsNamed('consumer_conflict_retry').length, 1);
      assert.equal(bus.entries.length, 1);
    });

    it(`gives up after ${MAX_PROCESS_ATTEMPTS} attempts and rejects`, async () => {
      db.beforeTransact = () => {
        throw transactionCanceled([{ Code: 'ConditionalCheckFailed' }, { Code: 'None' }]);
      };
      await assert.rejects(handlerFor()(activityLogged()), { name: 'TransactionCanceledException' });
      assert.equal(logsNamed('consumer_conflict_retry').length, MAX_PROCESS_ATTEMPTS - 1);
      assert.equal(bus.entries.length, 0);
    });

    it('a network failure while publishing rejects and leaves the record unsent', async () => {
      const event = activityLogged();
      bus.throwNext = 1;
      await assert.rejects(handlerFor()(event));
      const record = db.items.get(`${processedEventKey(CONSUMER, event.detail.eventId).pk}|PROCESSED`)!;
      assert.equal(record.sentAt, undefined);
      assert.equal(logsNamed('event_publish_failed')[0]!.errorCode, 'NetworkingError');
    });

    it('an outgoing event that breaks its contract is a bug: the handler rejects before committing', async () => {
      const handler = handlerFor(definition(async () => ({
        writes: [],
        publish: [{ source: 'teampulse.tracking', detailType: 'StreakUpdated', schemaVersion: 1, data: { currentStreak: -1 } }],
        outcome: 'applied',
      })));
      await assert.rejects(handler(activityLogged()), { name: 'InvalidOutgoingEventError' });
      assert.equal(db.transactionCount, 0);
    });
  });

  describe('logs', () => {
    it('carry the event identifiers and never a data value', async () => {
      const event = activityLogged();
      await handlerFor()(event);
      for (const entry of logs) {
        assert.equal(entry.service, CONSUMER);
        assert.equal(entry.consumer, CONSUMER);
        assert.equal(entry.eventId, event.detail.eventId);
        assert.equal(entry.correlationId, 'test-correlation');
        assert.equal(entry.detailType, 'ActivityLogged');
      }
      const text = JSON.stringify(logs);
      for (const value of [event.detail.data.userId, event.detail.data.habitId, 'hydration', '2026-11-30"']) {
        assert.ok(!text.includes(value), `logs contain ${value}`);
      }
    });
  });
});
