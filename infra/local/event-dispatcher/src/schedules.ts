// Scheduled messages, the local stand-in for EventBridge scheduled rules (specs/007-notifications-reminders
// research R10, R12, contracts/queue-delivery.md):
// - schedules.json is validated against schedules.schema.json beside it, names must be unique, and
//   SCHEDULE_<NAME>_EXPRESSION overrides an expression;
// - each schedule fires daily at its UTC minute and hour, sending the routed-event-shaped message
//   to its queue through the forwarder (with its retries), then re-arms for the next day;
// - POST /_local/schedules/{name}/run sends the same message now, for a chosen day, without retries.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { settingPrefix } from '@teampulse/lambda-shared';
import { Ajv2020, type ErrorObject } from 'ajv/dist/2020.js';
import { log } from './log.ts';
import { queueUrl, queueUrlSetting, type ForwardFields } from './queues.ts';

export const DEFAULT_SCHEDULES_FILE = '/app/contracts/events/schedules.json';

/** The account in a scheduled message, as in a forwarded one. */
const ACCOUNT = '000000000000';

const DAY_MS = 24 * 60 * 60 * 1000;

/** `cron(<minute> <hour> * * ? *)`, the only expressions the schema allows. */
const DAILY = /^cron\(([0-9]|[1-5][0-9]) ([0-9]|1[0-9]|2[0-3]) \* \* \? \*\)$/;

const CORRELATION_ID = /^[A-Za-z0-9._-]{1,64}$/;

const DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** One schedule (data-model.md section 11). */
export interface Schedule {
  name: string;
  expression: string;
  source: string;
  detailType: string;
  schemaVersion: number;
  target: { type: 'sqs'; queue: string };
}

/** A daily UTC time. */
export interface DailyTime {
  hour: number;
  minute: number;
}

/** The schedules file is invalid. `problems` lists every violation found. */
export class SchedulesFileError extends Error {
  readonly problems: readonly string[];

  constructor(file: string, problems: readonly string[]) {
    super(`Invalid schedules file ${file}:\n  - ${problems.join('\n  - ')}`);
    this.name = 'SchedulesFileError';
    this.problems = problems;
  }
}

function readJson(file: string): unknown {
  try {
    return JSON.parse(readFileSync(file, 'utf8')) as unknown;
  } catch (error) {
    throw new SchedulesFileError(file, [error instanceof Error ? error.message : String(error)]);
  }
}

function describe(errors: ErrorObject[] | null | undefined): string[] {
  return (errors ?? []).map((e) => {
    const where = e.instancePath === '' ? '(root)' : e.instancePath;
    const extra = e.keyword === 'additionalProperties' ? ` "${String(e.params.additionalProperty)}"` : '';
    return `${where} ${e.message ?? 'is invalid'}${extra}`;
  });
}

/** The override setting of a schedule: `reminder-due-daily` → `SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION`. */
export function expressionSetting(name: string): string {
  return `SCHEDULE_${settingPrefix(name)}_EXPRESSION`;
}

/**
 * Loads `file`, validates it against `schedules.schema.json` (next to it), checks that names are
 * unique, and applies `SCHEDULE_<NAME>_EXPRESSION` overrides. Throws SchedulesFileError listing every
 * problem; an invalid override is named by its setting, never its value.
 */
export function loadSchedules(file: string, env: NodeJS.ProcessEnv = process.env): Schedule[] {
  const content = readJson(file);
  const schema = readJson(join(dirname(file), 'schedules.schema.json')) as Record<string, unknown>;
  const validate = new Ajv2020({ allErrors: true, strict: true }).compile(schema);
  if (!validate(content)) {
    throw new SchedulesFileError(file, describe(validate.errors));
  }

  const schedules = (content as { schedules: Schedule[] }).schedules.map((s) => ({ ...s, target: { ...s.target } }));
  const problems: string[] = [];
  const seen = new Set<string>();
  for (const schedule of schedules) {
    if (seen.has(schedule.name)) {
      problems.push(`duplicate schedule name "${schedule.name}"`);
    }
    seen.add(schedule.name);

    const setting = expressionSetting(schedule.name);
    const override = env[setting]?.trim();
    if (override !== undefined && override !== '') {
      if (DAILY.test(override)) {
        schedule.expression = override;
      } else {
        problems.push(`${setting} must be a daily expression, cron(<minute> <hour> * * ? *)`);
      }
    }
  }
  if (problems.length > 0) {
    throw new SchedulesFileError(file, problems);
  }
  return schedules;
}

/** One problem per schedule whose target queue has no URL setting. */
export function checkScheduleTargets(schedules: readonly Schedule[], env: NodeJS.ProcessEnv = process.env): string[] {
  return schedules
    .filter((s) => queueUrl(s.target.queue, env) === undefined)
    .map((s) => `${queueUrlSetting(s.target.queue)} is required: the schedule ${s.name} targets the ${s.target.queue} queue`);
}

/** Every queue a schedule targets, once each. */
export function scheduleQueues(schedules: readonly Schedule[]): string[] {
  return [...new Set(schedules.map((s) => s.target.queue))];
}

/** The UTC minute and hour of a daily expression. Throws for any other expression. */
export function dailyTime(expression: string): DailyTime {
  const match = DAILY.exec(expression);
  if (match === null) {
    throw new Error(`Not a daily expression: ${expression}`);
  }
  return { minute: Number(match[1]), hour: Number(match[2]) };
}

/** The first occurrence of `time` strictly after `after`, in UTC. */
export function nextFireTime(time: DailyTime, after: Date): Date {
  const today = Date.UTC(after.getUTCFullYear(), after.getUTCMonth(), after.getUTCDate(), time.hour, time.minute);
  return new Date(today > after.getTime() ? today : today + DAY_MS);
}

/** `date` (`YYYY-MM-DD`) at the schedule's UTC time, or undefined when `date` isn't a real day. */
export function scheduledAtOn(schedule: Schedule, date: string): Date | undefined {
  const match = DATE.exec(date);
  if (match === null) {
    return undefined;
  }
  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])];
  const { hour, minute } = dailyTime(schedule.expression);
  const at = new Date(Date.UTC(year, month - 1, day, hour, minute));
  return at.getUTCFullYear() === year && at.getUTCMonth() === month - 1 && at.getUTCDate() === day ? at : undefined;
}

/** A time as EventBridge writes it: seconds, no fraction. */
export function eventTime(at: Date): string {
  return at.toISOString().slice(0, 19) + 'Z';
}

/**
 * The message a firing sends (contracts/queue-delivery.md): a routed event's shape, with `id`,
 * `eventId` and, unless given, `correlationId` all the new UUID, and the scheduled minute as `time`,
 * `occurredAt` and `scheduledAt`.
 */
export function scheduleMessage(schedule: Schedule, at: Date, id: string, correlationId: string, region: string): Record<string, unknown> {
  const time = eventTime(at);
  return {
    version: '0',
    id,
    'detail-type': schedule.detailType,
    source: schedule.source,
    account: ACCOUNT,
    time,
    region,
    resources: [],
    detail: {
      eventId: id,
      schemaVersion: schedule.schemaVersion,
      occurredAt: time,
      correlationId,
      data: { scheduledAt: time },
    },
  };
}

/** The parts of the queue forwarder a scheduler uses. */
export interface ScheduleSender {
  /** Sends once, throwing on failure (the run route). */
  sendOnce(queue: string, body: string): Promise<void>;
  /** Sends with the forwarder's retries; returns at once (the timers). */
  send(queue: string, body: string, fields: ForwardFields): void;
}

export interface SchedulerOptions {
  schedules: readonly Schedule[];
  sender: ScheduleSender;
  region: string;
  /** False arms no timer; the run route still works. */
  enabled: boolean;
  /** The current time in epoch milliseconds. Tests inject a fake clock. */
  now?(): number;
  /** Schedules a firing. Tests inject a fake clock. */
  setTimer?(fn: () => void, ms: number): void;
  /** A new UUID per message. */
  newId?(): string;
}

/** The result of a run request. */
export interface RunResult {
  status: number;
  body: unknown;
}

export class Scheduler {
  readonly #options: SchedulerOptions;
  readonly #now: () => number;
  readonly #setTimer: (fn: () => void, ms: number) => void;
  readonly #newId: () => string;
  #stopped = false;

  constructor(options: SchedulerOptions) {
    this.#options = options;
    this.#now = options.now ?? Date.now;
    this.#setTimer = options.setTimer ?? ((fn, ms) => void setTimeout(fn, ms));
    this.#newId = options.newId ?? randomUUID;
  }

  /** Arms one timer per schedule for its next UTC fire time, unless disabled. */
  start(): void {
    if (!this.#options.enabled) {
      log('Information', 'schedules', 'Schedules are disabled (SCHEDULES_ENABLED=false); no timer is armed', {
        eventName: 'schedules_disabled',
      });
      return;
    }
    for (const schedule of this.#options.schedules) {
      this.#arm(schedule, new Date(this.#now()));
    }
  }

  /** Stops re-arming; a timer already set fires nothing. */
  stop(): void {
    this.#stopped = true;
  }

  /**
   * Sends `name`'s message now for `date` (`YYYY-MM-DD`), once, with an optional correlation ID:
   * 202 with the identifiers, 404 for an unknown schedule, 400 for a bad date or correlation ID,
   * 503 when the queue can't be reached.
   */
  async run(name: string, date: string | null, correlationId: string | null): Promise<RunResult> {
    const schedule = this.#options.schedules.find((s) => s.name === name);
    if (schedule === undefined) {
      return { status: 404, body: { message: `Unknown schedule "${name}".` } };
    }
    const at = date === null ? undefined : scheduledAtOn(schedule, date);
    if (at === undefined) {
      return { status: 400, body: { message: 'date is required, as YYYY-MM-DD.' } };
    }
    if (correlationId !== null && !CORRELATION_ID.test(correlationId)) {
      return { status: 400, body: { message: 'correlationId must match ^[A-Za-z0-9._-]{1,64}$.' } };
    }

    const id = this.#newId();
    const correlation = correlationId ?? id;
    const body = JSON.stringify(scheduleMessage(schedule, at, id, correlation, this.#options.region));
    try {
      await this.#options.sender.sendOnce(schedule.target.queue, body);
    } catch (error) {
      log('Warning', 'schedules', `Running ${schedule.name} failed: the ${schedule.target.queue} queue can't be reached`, {
        eventName: 'schedule_run_failed',
        schedule: schedule.name,
        queue: schedule.target.queue,
        eventId: id,
        correlationId: correlation,
        errorCode: error instanceof Error ? error.name : 'Error',
      });
      return { status: 503, body: { message: `The ${schedule.target.queue} queue can't be reached.` } };
    }

    this.#logFired(schedule, at, id, correlation, 'local-run');
    return {
      status: 202,
      body: { schedule: schedule.name, queue: schedule.target.queue, eventId: id, correlationId: correlation, scheduledAt: eventTime(at) },
    };
  }

  #arm(schedule: Schedule, after: Date): void {
    const at = nextFireTime(dailyTime(schedule.expression), after);
    this.#setTimer(() => this.#fire(schedule, at), Math.max(0, at.getTime() - this.#now()));
    log('Information', 'schedules', `Armed ${schedule.name} for ${eventTime(at)}`, {
      eventName: 'schedule_armed',
      schedule: schedule.name,
      expression: schedule.expression,
      nextFireAt: eventTime(at),
    });
  }

  #fire(schedule: Schedule, at: Date): void {
    if (this.#stopped) {
      return;
    }
    const id = this.#newId();
    const body = JSON.stringify(scheduleMessage(schedule, at, id, id, this.#options.region));
    this.#options.sender.send(schedule.target.queue, body, { eventId: id, detailType: schedule.detailType, correlationId: id });
    this.#logFired(schedule, at, id, id, 'timer');
    // The next firing is a day after this one's scheduled minute, so a late timer doesn't drift.
    this.#arm(schedule, at);
  }

  #logFired(schedule: Schedule, at: Date, id: string, correlationId: string, trigger: 'timer' | 'local-run'): void {
    log('Information', 'schedules', `Schedule ${schedule.name} fired for ${eventTime(at)}`, {
      eventName: 'schedule_fired',
      schedule: schedule.name,
      queue: schedule.target.queue,
      eventId: id,
      correlationId,
      scheduledAt: eventTime(at),
      trigger,
    });
  }
}

/** The schedule name of a run path, `/_local/schedules/{name}/run`, or undefined for any other path. */
export function runPathName(pathname: string): string | undefined {
  const match = /^\/_local\/schedules\/([^/]+)\/run$/.exec(pathname);
  if (match === null) {
    return undefined;
  }
  try {
    return decodeURIComponent(match[1] ?? '');
  } catch {
    return undefined;
  }
}

/** Serves `POST /_local/schedules/{name}/run?date=…[&correlationId=…]`. */
export function handleScheduleRun(name: string, query: URLSearchParams, scheduler: Scheduler): Promise<RunResult> {
  return scheduler.run(name, query.get('date'), query.get('correlationId'));
}
