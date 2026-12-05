// The message a schedule's rule sends to its queue, built for a chosen date (specs/008-aws-deployment
// contracts/cloud-verification.md "The reminder message"; slice 8 research R10's transformer output).
// Used by `npm run reminders -w @teampulse/aws` and the cloud check's reminder run.
import { existsSync, readFileSync } from 'node:fs';

/** One entry of contracts/events/schedules.json. */
export interface ScheduleEntry {
  name: string;
  expression: string;
  source: string;
  detailType: string;
  schemaVersion: number;
  target: { type: 'sqs'; queue: string };
}

/** The values the rule would take from the scheduled event. */
export interface ReminderValues {
  /** The scheduled event's id: a new UUID. */
  id: string;
  /** The day, `YYYY-MM-DD`. */
  date: string;
  /** The account the rule runs in. */
  account: string;
  /** The deployment's region. */
  region: string;
}

const DAILY = /^cron\((\d{1,2}) (\d{1,2}) \* \* \? \*\)$/;
const DATE = /^\d{4}-\d{2}-\d{2}$/;

/** The schedule's time on `date`, `YYYY-MM-DDTHH:MM:00Z`, from its daily cron expression. */
export function scheduleTime(expression: string, date: string): string {
  const match = DAILY.exec(expression);
  if (!match) {
    throw new Error(`${expression} is not a daily expression`);
  }
  if (!DATE.test(date) || Number.isNaN(Date.parse(`${date}T00:00:00Z`))) {
    throw new Error(`${date} is not a date (YYYY-MM-DD)`);
  }
  const pad = (n: string) => n.padStart(2, '0');
  return `${date}T${pad(match[2]!)}:${pad(match[1]!)}:00Z`;
}

/** The body the scheduled rule's input transformer writes, for the given values. */
export function reminderMessage(schedule: ScheduleEntry, values: ReminderValues): Record<string, unknown> {
  const time = scheduleTime(schedule.expression, values.date);
  return {
    version: '0',
    id: values.id,
    'detail-type': schedule.detailType,
    source: schedule.source,
    account: values.account,
    time,
    region: values.region,
    resources: [],
    detail: {
      eventId: values.id,
      schemaVersion: schedule.schemaVersion,
      occurredAt: time,
      correlationId: values.id,
      data: { scheduledAt: time },
    },
  };
}

/** The named entry of contracts/events/schedules.json (in the image, or the repository). */
export function loadSchedule(name: string): ScheduleEntry {
  for (const candidate of ['../contracts/events/schedules.json', '../../../../contracts/events/schedules.json']) {
    const url = new URL(candidate, import.meta.url);
    if (existsSync(url)) {
      const entry = (JSON.parse(readFileSync(url, 'utf8')) as { schedules: ScheduleEntry[] }).schedules.find((s) => s.name === name);
      if (!entry) {
        throw new Error(`schedules.json has no schedule "${name}"`);
      }
      return entry;
    }
  }
  throw new Error('contracts/events/schedules.json not found next to the smoke checks');
}
