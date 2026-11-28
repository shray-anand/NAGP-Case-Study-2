// Calendar days for logging (specs/003-habits-activity-logging research R12). An entry's day is the
// device's local date as YYYY-MM-DD. The app offers exactly today and the 7 days before, never
// before the local date the habit was created; the server accepts a slightly wider window so
// every time zone fits. `today` is always passed in, so tests don't depend on the clock.

/** How many days before today can still be logged. */
export const LOGGABLE_PAST_DAYS = 7;

const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** The local calendar date of `date` as YYYY-MM-DD. */
export function toIsoDate(date: Date): string {
  const year = String(date.getFullYear()).padStart(4, '0');
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

/** Today on the device's clock, as YYYY-MM-DD. */
export function localToday(now: Date = new Date()): string {
  return toIsoDate(now);
}

/** Whether `value` is a real calendar date written as YYYY-MM-DD. */
export function isIsoDate(value: string): boolean {
  const match = ISO_DATE.exec(value);
  if (!match) {
    return false;
  }
  const [year, month, day] = [Number(match[1]), Number(match[2]), Number(match[3])];
  const date = new Date(Date.UTC(year, month - 1, day));
  return date.getUTCFullYear() === year && date.getUTCMonth() === month - 1 && date.getUTCDate() === day;
}

/** `isoDate` moved by `days` calendar days (negative for earlier). Pure date arithmetic, no time zone. */
export function addDays(isoDate: string, days: number): string {
  const match = ISO_DATE.exec(isoDate);
  if (!match) {
    throw new Error(`Not a YYYY-MM-DD date: ${isoDate}`);
  }
  const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3]) + days));
  return date.toISOString().slice(0, 10);
}

/**
 * The days a habit can be logged on, oldest first: today and the 7 days before, but not before the
 * local date of `createdAt` (FR-015). A habit created today can be logged for today only.
 */
export function loggableDays(createdAt: string, today: string): string[] {
  const created = toIsoDate(new Date(createdAt));
  const days: string[] = [];
  for (let offset = LOGGABLE_PAST_DAYS; offset >= 0; offset--) {
    const day = addDays(today, -offset);
    if (day >= created) {
      days.push(day);
    }
  }
  return days;
}

/** A short label for a day in the strip, for example "Today", "Yesterday" or "Wed 25 Nov". */
export function dayLabel(isoDate: string, today: string): string {
  if (isoDate === today) {
    return 'Today';
  }
  if (isoDate === addDays(today, -1)) {
    return 'Yesterday';
  }
  const [year, month, day] = isoDate.split('-').map(Number) as [number, number, number];
  return new Date(Date.UTC(year, month - 1, day)).toLocaleDateString('en-GB', {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    timeZone: 'UTC',
  });
}
