// The analytics rules' writing side, as pure functions (specs/006-insights-manager-view
// data-model.md sections 1, 2, 3, 5 and 7, research R4 and R10). The rules are written once in
// backend/services/insight/analytics-rules/README.md; test/projection.test.ts checks these functions
// against its cases.json.

/** A habit's status on one day, as ActivityLogged carries it. */
export type DayStatusValue = 'done' | 'missed';

/** How long the aggregator keeps an item, and how far back runs are kept (research R10). */
export const RETENTION_DAYS = 400;

const MS_PER_DAY = 24 * 60 * 60 * 1000;
const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** Days since 1970-01-01 of a `YYYY-MM-DD` date. */
export function dayNumber(date: string): number {
  const match = ISO_DATE.exec(date);
  if (!match) {
    throw new Error(`Not a YYYY-MM-DD date: ${date}`);
  }
  return Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])) / MS_PER_DAY;
}

/** The date `days` after `date` (negative goes back). */
export function addDays(date: string, days: number): string {
  return fromDayNumber(dayNumber(date) + days);
}

function fromDayNumber(n: number): string {
  return new Date(n * MS_PER_DAY).toISOString().slice(0, 10);
}

/** The UTC date of a timestamp. */
export function utcDate(timestamp: string | Date): string {
  return new Date(timestamp).toISOString().slice(0, 10);
}

/** One run: an interval of done days, both ends inclusive, as day numbers. */
export interface Run {
  start: number;
  end: number;
}

/** Parses `"<start>/<end>"`. */
export function parseRun(run: string): Run {
  const [start = '', end = ''] = run.split('/');
  return { start: dayNumber(start), end: dayNumber(end) };
}

/** Formats a run as `"<start>/<end>"`. */
export function formatRun(run: Run): string {
  return `${fromDayNumber(run.start)}/${fromDayNumber(run.end)}`;
}

/**
 * Sets one day of a habit to done or not done (`HabitRuns.runs`, data-model.md section 1). Done
 * inserts the day and merges it with its neighbours; not done removes it, which shrinks, splits or
 * removes its interval. A day already in that state changes nothing. The result stays sorted,
 * non-overlapping and non-adjacent.
 */
export function setDay(runs: readonly string[], date: string, done: boolean): string[] {
  const day = dayNumber(date);
  const parsed = runs.map(parseRun);
  const result: Run[] = [];
  if (done) {
    let merged: Run = { start: day, end: day };
    for (const run of parsed) {
      if (run.end < merged.start - 1 || run.start > merged.end + 1) {
        result.push(run);
      } else {
        merged = { start: Math.min(run.start, merged.start), end: Math.max(run.end, merged.end) };
      }
    }
    result.push(merged);
  } else {
    for (const run of parsed) {
      if (day < run.start || day > run.end) {
        result.push(run);
        continue;
      }
      if (run.start < day) {
        result.push({ start: run.start, end: day - 1 });
      }
      if (day < run.end) {
        result.push({ start: day + 1, end: run.end });
      }
    }
  }
  return result.sort((a, b) => a.start - b.start).map(formatRun);
}

/** Drops the intervals that end more than 400 days before `today` (research R10). */
export function pruneRuns(runs: readonly string[], today: string): string[] {
  const oldest = dayNumber(today) - RETENTION_DAYS;
  return runs.filter((run) => parseRun(run).end >= oldest);
}

/** The changes to a member day's (and a team bucket's) counts when a habit's day moves from `old` to `next`. */
export interface Deltas {
  done: number;
  missed: number;
}

/** `dd = [new = done] − [old = done]`, `dm = [new = missed] − [old = missed]` (data-model.md section 7). */
export function deltas(old: DayStatusValue | undefined, next: DayStatusValue): Deltas {
  return {
    done: (next === 'done' ? 1 : 0) - (old === 'done' ? 1 : 0),
    missed: (next === 'missed' ? 1 : 0) - (old === 'missed' ? 1 : 0),
  };
}

/**
 * Whether an incoming change replaces a stored one (data-model.md section 2): a later `occurredAt`,
 * or the same one and a greater `eventId` (ordinal). Timestamps are compared to the microsecond,
 * because Tracking writes them with that precision.
 */
export function isNewer(incoming: { occurredAt: string; eventId: string }, stored: { changedAt: string; eventId: string }): boolean {
  const incomingTime = microseconds(incoming.occurredAt);
  const storedTime = microseconds(stored.changedAt);
  if (incomingTime !== storedTime) {
    return incomingTime > storedTime;
  }
  return incoming.eventId > stored.eventId;
}

function microseconds(timestamp: string): number {
  const fraction = /\.(\d+)/.exec(timestamp)?.[1] ?? '';
  return Date.parse(timestamp) * 1000 + Number(fraction.slice(3, 6).padEnd(3, '0'));
}

/** `HabitRuns.expiresAt`: epoch seconds of the write's time + 400 days. */
export function writeExpiresAt(now: Date): number {
  return Math.floor(now.getTime() / 1000) + RETENTION_DAYS * 24 * 60 * 60;
}

/** `HabitDayStatus.expiresAt`, `MemberDay.expiresAt`, `TeamBucket.expiresAt`: epoch seconds of `date` + 400 days, 00:00 UTC. */
export function dateExpiresAt(date: string): number {
  return (dayNumber(date) + RETENTION_DAYS) * 24 * 60 * 60;
}
