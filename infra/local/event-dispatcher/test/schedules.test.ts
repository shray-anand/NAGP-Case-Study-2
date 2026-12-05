// Scheduled messages (specs/007-notifications-reminders tasks T027, research R10, R12,
// contracts/queue-delivery.md): the schedules file, overrides, the next UTC fire time, the message a
// firing sends, and POST /_local/schedules/{name}/run.
import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterEach, beforeEach, describe, it } from 'node:test';
import { Ajv2020 } from 'ajv/dist/2020.js';
import ajvFormats from 'ajv-formats';
import { ConfigError, loadConfig } from '../src/config.ts';
import { setLogSink } from '../src/log.ts';
import type { ForwardFields } from '../src/queues.ts';
import {
  Scheduler,
  SchedulesFileError,
  checkScheduleTargets,
  dailyTime,
  expressionSetting,
  handleScheduleRun,
  loadSchedules,
  nextFireTime,
  runPathName,
  scheduleQueues,
  type Schedule,
  type ScheduleSender,
} from '../src/schedules.ts';

const here = dirname(fileURLToPath(import.meta.url));
const contractsDir = join(here, '..', '..', '..', '..', 'contracts', 'events');
const shippedSchedules = join(contractsDir, 'schedules.json');
const shippedElasticMq = join(here, '..', '..', 'elasticmq', 'elasticmq.conf');
const ENV = { NOTIFICATION_QUEUE_URL: 'http://elasticmq:9324/000000000000/notification' };

let logs: Array<Record<string, unknown>> = [];
beforeEach(() => {
  logs = [];
  setLogSink((line) => logs.push(JSON.parse(line) as Record<string, unknown>));
});
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const reminderDue = (): Schedule => ({
  name: 'reminder-due-daily',
  expression: 'cron(0 17 * * ? *)',
  source: 'teampulse.scheduler',
  detailType: 'ReminderDue',
  schemaVersion: 1,
  target: { type: 'sqs', queue: 'notification' },
});

/** Writes a schedules file beside a copy of the real schema. */
function schedulesFile(content: unknown): string {
  const dir = mkdtempSync(join(tmpdir(), 'schedules-'));
  writeFileSync(join(dir, 'schedules.schema.json'), readFileSync(join(contractsDir, 'schedules.schema.json')));
  const file = join(dir, 'schedules.json');
  writeFileSync(file, typeof content === 'string' ? content : JSON.stringify(content));
  return file;
}

function problemsOf(fn: () => unknown): readonly string[] {
  try {
    fn();
  } catch (error) {
    assert.ok(error instanceof SchedulesFileError, String(error));
    return error.problems;
  }
  assert.fail('expected SchedulesFileError');
}

/** A clock whose timers run only when advanced, starting at a chosen time. */
class Clock {
  #now: number;
  #timers: Array<{ at: number; fn: () => void }> = [];

  constructor(start: string) {
    this.#now = Date.parse(start);
  }

  now = (): number => this.#now;

  setTimer = (fn: () => void, ms: number): void => {
    this.#timers.push({ at: this.#now + ms, fn });
  };

  /** When each armed timer fires, as ISO times. */
  get armed(): string[] {
    return this.#timers.map((t) => new Date(t.at).toISOString());
  }

  /** Moves time to `to`, running every timer that falls due, in order. */
  advanceTo(to: string): void {
    const target = Date.parse(to);
    for (;;) {
      const next = this.#timers.filter((t) => t.at <= target).sort((a, b) => a.at - b.at)[0];
      if (next === undefined) {
        break;
      }
      this.#timers = this.#timers.filter((t) => t !== next);
      this.#now = next.at;
      next.fn();
    }
    this.#now = target;
  }
}

class FakeSender implements ScheduleSender {
  readonly once: Array<{ queue: string; body: string }> = [];
  readonly retried: Array<{ queue: string; body: string; fields: ForwardFields }> = [];
  fail = false;

  async sendOnce(queue: string, body: string): Promise<void> {
    if (this.fail) {
      throw Object.assign(new Error('connect ECONNREFUSED'), { name: 'NetworkingError' });
    }
    this.once.push({ queue, body });
  }

  send(queue: string, body: string, fields: ForwardFields): void {
    this.retried.push({ queue, body, fields });
  }
}

function scheduler(options: { start?: string; enabled?: boolean; schedules?: Schedule[] } = {}) {
  const clock = new Clock(options.start ?? '2026-12-04T10:00:00.000Z');
  const sender = new FakeSender();
  let ids = 0;
  const s = new Scheduler({
    schedules: options.schedules ?? [reminderDue()],
    sender,
    region: 'us-east-1',
    enabled: options.enabled ?? true,
    now: clock.now,
    setTimer: clock.setTimer,
    newId: () => `00000000-0000-4000-8000-${String(++ids).padStart(12, '0')}`,
  });
  return { scheduler: s, clock, sender };
}

/** Validates a message against envelope.schema.json and, for its data, reminder-due.schema.json. */
function messageProblems(message: Record<string, unknown>): string[] {
  const ajv = new Ajv2020({ allErrors: true, strict: true });
  ajvFormats.default(ajv);
  for (const keyword of ['x-source', 'x-detail-type', 'x-schema-version']) {
    ajv.addKeyword(keyword);
  }
  const envelope = ajv.compile(JSON.parse(readFileSync(join(contractsDir, 'envelope.schema.json'), 'utf8')) as object);
  const data = ajv.compile(JSON.parse(readFileSync(join(contractsDir, 'reminder-due.schema.json'), 'utf8')) as object);
  const detail = message.detail as Record<string, unknown>;
  return [
    ...(envelope(detail) ? [] : (envelope.errors ?? []).map((e) => `detail${e.instancePath} ${e.message}`)),
    ...(data(detail.data) ? [] : (data.errors ?? []).map((e) => `data${e.instancePath} ${e.message}`)),
  ];
}

describe('the schedules file', () => {
  it('loads the shipped file: one daily reminder schedule to the notification queue', () => {
    const schedules = loadSchedules(shippedSchedules, {});
    assert.deepEqual(schedules, [reminderDue()]);
    assert.deepEqual(scheduleQueues(schedules), ['notification']);
  });

  it('every queue the shipped schedules target is declared in elasticmq.conf', () => {
    const conf = readFileSync(shippedElasticMq, 'utf8');
    for (const queue of scheduleQueues(loadSchedules(shippedSchedules, {}))) {
      assert.match(conf, new RegExp(`\\n\\s*${queue}\\s*\\{`), `${queue} is not declared`);
    }
  });

  it('rejects anything but a daily UTC expression', () => {
    for (const expression of ['cron(0 17 ? * MON *)', 'rate(1 day)', 'cron(60 17 * * ? *)', 'cron(0 24 * * ? *)', 'cron(0 17 1 * ? *)']) {
      const problems = problemsOf(() => loadSchedules(schedulesFile({ schedules: [{ ...reminderDue(), expression }] }), {}));
      assert.ok(problems.some((p) => p.includes('/schedules/0/expression')), `${expression}: ${problems.join('; ')}`);
    }
  });

  it('rejects unknown fields, other target types and queues, and bad names', () => {
    const cases: Array<[unknown, string]> = [
      [{ ...reminderDue(), note: 'x' }, 'note'],
      [{ ...reminderDue(), target: { type: 'lambda', queue: 'notification' } }, '/target/type'],
      [{ ...reminderDue(), target: { type: 'sqs', queue: 'other' } }, '/target/queue'],
      [{ ...reminderDue(), name: 'Reminder Due' }, '/name'],
      [{ ...reminderDue(), schemaVersion: 0 }, '/schemaVersion'],
    ];
    for (const [schedule, where] of cases) {
      const problems = problemsOf(() => loadSchedules(schedulesFile({ schedules: [schedule] }), {}));
      assert.ok(problems.some((p) => p.includes(where)), `${where}: ${problems.join('; ')}`);
    }
  });

  it('rejects duplicate names and unreadable JSON', () => {
    const duplicates = problemsOf(() => loadSchedules(schedulesFile({ schedules: [reminderDue(), reminderDue()] }), {}));
    assert.deepEqual(duplicates, ['duplicate schedule name "reminder-due-daily"']);
    assert.equal(problemsOf(() => loadSchedules(schedulesFile('{ not json'), {})).length, 1);
  });

  it('SCHEDULE_<NAME>_EXPRESSION overrides the expression, and a bad one is named by its setting only', () => {
    assert.equal(expressionSetting('reminder-due-daily'), 'SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION');
    const [overridden] = loadSchedules(shippedSchedules, { SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION: 'cron(30 6 * * ? *)' });
    assert.equal(overridden?.expression, 'cron(30 6 * * ? *)');
    assert.equal(loadSchedules(shippedSchedules, { SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION: ' ' })[0]?.expression, 'cron(0 17 * * ? *)');

    const problems = problemsOf(() => loadSchedules(shippedSchedules, { SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION: 'rate(5 minutes)' }));
    assert.deepEqual(problems, ['SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION must be a daily expression, cron(<minute> <hour> * * ? *)']);
  });

  it('a schedule whose queue has no URL stops startup', () => {
    assert.deepEqual(checkScheduleTargets([reminderDue()], ENV), []);
    assert.deepEqual(checkScheduleTargets([reminderDue()], {}), [
      'NOTIFICATION_QUEUE_URL is required: the schedule reminder-due-daily targets the notification queue',
    ]);
  });

  it('reads SCHEDULES_FILE and SCHEDULES_ENABLED', () => {
    const defaults = loadConfig({ AWS_REGION: 'us-east-1' });
    assert.equal(defaults.schedulesFile, '/app/contracts/events/schedules.json');
    assert.equal(defaults.schedulesEnabled, true);
    const set = loadConfig({ AWS_REGION: 'us-east-1', SCHEDULES_FILE: '/x/s.json', SCHEDULES_ENABLED: 'FALSE' });
    assert.equal(set.schedulesFile, '/x/s.json');
    assert.equal(set.schedulesEnabled, false);
    assert.throws(
      () => loadConfig({ AWS_REGION: 'us-east-1', SCHEDULES_ENABLED: 'no' }),
      (e: unknown) => e instanceof ConfigError && e.problems.includes('SCHEDULES_ENABLED must be true or false'),
    );
  });
});

describe('the next fire time', () => {
  const at = (time: string, now: string) => nextFireTime(dailyTime(time), new Date(now)).toISOString();

  it('is today before the time, and tomorrow at or after it', () => {
    assert.equal(at('cron(0 17 * * ? *)', '2026-12-04T10:00:00.000Z'), '2026-12-04T17:00:00.000Z');
    assert.equal(at('cron(0 17 * * ? *)', '2026-12-04T16:59:59.999Z'), '2026-12-04T17:00:00.000Z');
    assert.equal(at('cron(0 17 * * ? *)', '2026-12-04T17:00:00.000Z'), '2026-12-05T17:00:00.000Z');
    assert.equal(at('cron(0 17 * * ? *)', '2026-12-04T17:00:00.001Z'), '2026-12-05T17:00:00.000Z');
  });

  it('crosses midnight, month ends, leap days and year ends in UTC', () => {
    assert.equal(at('cron(0 0 * * ? *)', '2026-12-04T23:59:00.000Z'), '2026-12-05T00:00:00.000Z');
    assert.equal(at('cron(59 23 * * ? *)', '2026-12-04T23:59:30.000Z'), '2026-12-05T23:59:00.000Z');
    assert.equal(at('cron(0 17 * * ? *)', '2026-01-31T18:00:00.000Z'), '2026-02-01T17:00:00.000Z');
    assert.equal(at('cron(0 17 * * ? *)', '2028-02-28T18:00:00.000Z'), '2028-02-29T17:00:00.000Z');
    assert.equal(at('cron(0 17 * * ? *)', '2026-12-31T18:00:00.000Z'), '2027-01-01T17:00:00.000Z');
  });
});

describe('the timers', () => {
  it('arm one timer per schedule for its next UTC time', () => {
    const { scheduler: s, clock } = scheduler();
    s.start();
    assert.deepEqual(clock.armed, ['2026-12-04T17:00:00.000Z']);
    assert.ok(logs.some((l) => l.eventName === 'schedule_armed' && l.nextFireAt === '2026-12-04T17:00:00Z'));
  });

  it('arm nothing when disabled', () => {
    const { scheduler: s, clock } = scheduler({ enabled: false });
    s.start();
    assert.deepEqual(clock.armed, []);
  });

  it('a firing sends exactly the contract message with retries, logs schedule_fired and re-arms for the next day', () => {
    const { scheduler: s, clock, sender } = scheduler();
    s.start();
    clock.advanceTo('2026-12-04T17:00:00.250Z');

    const sent = sender.retried[0];
    assert.equal(sender.retried.length, 1);
    assert.ok(sent);
    assert.equal(sent.queue, 'notification');
    const id = '00000000-0000-4000-8000-000000000001';
    const message = JSON.parse(sent.body) as Record<string, unknown>;
    assert.deepEqual(message, {
      version: '0',
      id,
      'detail-type': 'ReminderDue',
      source: 'teampulse.scheduler',
      account: '000000000000',
      time: '2026-12-04T17:00:00Z',
      region: 'us-east-1',
      resources: [],
      detail: { eventId: id, schemaVersion: 1, occurredAt: '2026-12-04T17:00:00Z', correlationId: id, data: { scheduledAt: '2026-12-04T17:00:00Z' } },
    });
    assert.deepEqual(messageProblems(message), []);
    assert.deepEqual(sent.fields, { eventId: id, detailType: 'ReminderDue', correlationId: id });

    const fired = logs.find((l) => l.eventName === 'schedule_fired');
    assert.equal(fired?.trigger, 'timer');
    assert.equal(fired?.scheduledAt, '2026-12-04T17:00:00Z');
    assert.equal(fired?.eventId, id);
    assert.deepEqual(clock.armed, ['2026-12-05T17:00:00.000Z']);

    clock.advanceTo('2026-12-06T18:00:00.000Z');
    assert.equal(sender.retried.length, 3);
    assert.deepEqual(clock.armed, ['2026-12-07T17:00:00.000Z']);
  });

  it('fire nothing after stop', () => {
    const { scheduler: s, clock, sender } = scheduler();
    s.start();
    s.stop();
    clock.advanceTo('2026-12-05T00:00:00.000Z');
    assert.equal(sender.retried.length, 0);
  });
});

describe('POST /_local/schedules/{name}/run', () => {
  const query = (params: Record<string, string>) => new URLSearchParams(params);

  it('matches only the run path', () => {
    assert.equal(runPathName('/_local/schedules/reminder-due-daily/run'), 'reminder-due-daily');
    assert.equal(runPathName('/_local/schedules/reminder-due-daily'), undefined);
    assert.equal(runPathName('/_local/schedules/a/b/run'), undefined);
    assert.equal(runPathName('/_local/schedules/%E0%A4%A/run'), undefined);
  });

  it('sends the message for the chosen day at the schedule time, once, and answers 202', async () => {
    const { scheduler: s, sender } = scheduler({ enabled: false });
    const result = await handleScheduleRun('reminder-due-daily', query({ date: '2026-12-06' }), s);

    const id = '00000000-0000-4000-8000-000000000001';
    assert.equal(result.status, 202);
    assert.deepEqual(result.body, {
      schedule: 'reminder-due-daily',
      queue: 'notification',
      eventId: id,
      correlationId: id,
      scheduledAt: '2026-12-06T17:00:00Z',
    });
    assert.equal(sender.once.length, 1);
    assert.equal(sender.retried.length, 0);
    const message = JSON.parse(sender.once[0]?.body ?? '{}') as Record<string, unknown>;
    assert.deepEqual(messageProblems(message), []);
    assert.equal(message.time, '2026-12-06T17:00:00Z');
    assert.equal(logs.find((l) => l.eventName === 'schedule_fired')?.trigger, 'local-run');
  });

  it('honours a correlation ID', async () => {
    const { scheduler: s, sender } = scheduler();
    const result = await handleScheduleRun('reminder-due-daily', query({ date: '2026-12-06', correlationId: 'smoke-notifications-1' }), s);
    assert.equal(result.status, 202);
    assert.equal((result.body as { correlationId: string }).correlationId, 'smoke-notifications-1');
    const detail = (JSON.parse(sender.once[0]?.body ?? '{}') as { detail: Record<string, unknown> }).detail;
    assert.equal(detail.correlationId, 'smoke-notifications-1');
    assert.notEqual(detail.eventId, 'smoke-notifications-1');
  });

  it('answers 404 for an unknown schedule', async () => {
    const { scheduler: s, sender } = scheduler();
    const result = await handleScheduleRun('weekly', query({ date: '2026-12-06' }), s);
    assert.equal(result.status, 404);
    assert.equal(sender.once.length, 0);
  });

  it('answers 400 for a missing or invalid date or correlation ID', async () => {
    const { scheduler: s, sender } = scheduler();
    const cases: Array<Record<string, string>> = [
      {},
      { date: '' },
      { date: '2026-12-6' },
      { date: '2026-13-01' },
      { date: '2026-02-29' },
      { date: 'tomorrow' },
      { date: '2026-12-06', correlationId: 'bad id!' },
      { date: '2026-12-06', correlationId: 'x'.repeat(65) },
    ];
    for (const params of cases) {
      const result = await handleScheduleRun('reminder-due-daily', query(params), s);
      assert.equal(result.status, 400, JSON.stringify(params));
    }
    assert.equal(sender.once.length, 0);
  });

  it('answers 503 when the queue fails, without retrying', async () => {
    const { scheduler: s, sender } = scheduler();
    sender.fail = true;
    const result = await handleScheduleRun('reminder-due-daily', query({ date: '2026-12-06' }), s);
    assert.equal(result.status, 503);
    assert.equal(sender.retried.length, 0);
    assert.ok(logs.some((l) => l.eventName === 'schedule_run_failed' && l.errorCode === 'NetworkingError'));
    assert.ok(!logs.some((l) => l.eventName === 'schedule_fired'));
  });
});
