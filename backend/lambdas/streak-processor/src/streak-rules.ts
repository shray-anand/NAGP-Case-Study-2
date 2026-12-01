// The processor half of the streak rules (backend/services/tracking/streak-rules/README.md,
// specs/004-event-pipeline-streaks data-model.md section 4). Pure functions on calendar dates:
// no time zone, no clock. Tested against the shared cases.json (FR-015).

export type DayStatusValue = 'done' | 'missed';

export interface DayEntry {
  /** `YYYY-MM-DD`. */
  date: string;
  status: DayStatusValue;
}

export interface StreakValues {
  /** The run ending on `latestDoneDate`, or 0 when there is none or a later day is missed. */
  currentStreak: number;
  /** The longest run. */
  longestStreak: number;
  /** The latest done day, or null. */
  latestDoneDate: string | null;
}

const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;
const MS_PER_DAY = 24 * 60 * 60 * 1000;

/** The day number of a `YYYY-MM-DD` date (days since 1970-01-01), for consecutive-day checks. */
export function dayNumber(date: string): number {
  const match = ISO_DATE.exec(date);
  if (!match) {
    throw new Error(`Not a YYYY-MM-DD date: ${date}`);
  }
  return Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])) / MS_PER_DAY;
}

/** Computes the processor values from a habit's day statuses (at most one per date). */
export function computeStreak(days: readonly DayEntry[]): StreakValues {
  const done = days
    .filter((d) => d.status === 'done')
    .map((d) => ({ date: d.date, day: dayNumber(d.date) }))
    .sort((a, b) => a.day - b.day);

  const latest = done.at(-1);
  if (latest === undefined) {
    return { currentStreak: 0, longestStreak: 0, latestDoneDate: null };
  }

  let longestStreak = 0;
  let run = 0;
  let previous: number | undefined;
  for (const { day } of done) {
    run = previous !== undefined && day === previous + 1 ? run + 1 : 1;
    longestStreak = Math.max(longestStreak, run);
    previous = day;
  }
  // `run` is now the run ending on the latest done day.

  const brokenAfter = days.some((d) => d.status === 'missed' && dayNumber(d.date) > latest.day);
  return { currentStreak: brokenAfter ? 0 : run, longestStreak, latestDoneDate: latest.date };
}

/**
 * Whether a change replaces the stored one for the same day (data-model.md section 2): a later
 * `occurredAt` wins, and on a tie the greater `eventId` (ordinal comparison).
 */
export function isNewerChange(
  incoming: { occurredAt: string; eventId: string },
  stored: { changedAt: string; eventId: string },
): boolean {
  const incomingTime = Date.parse(incoming.occurredAt);
  const storedTime = Date.parse(stored.changedAt);
  if (incomingTime !== storedTime) {
    return incomingTime > storedTime;
  }
  return incoming.eventId > stored.eventId;
}
