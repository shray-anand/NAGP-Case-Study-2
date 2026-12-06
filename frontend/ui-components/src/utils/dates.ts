// Calendar dates for display in the browser's locale (specs/005 and 006 contracts/ui-components.md,
// and tp-week-ribbon). A date is a day, not an instant: it is read and shown in UTC, so it never
// shifts with the time zone. Anything that isn't a YYYY-MM-DD date is returned as it is.
import { DAY_AND_MONTH, DAY_OF_MONTH, ISO_DATE, LONG_DATE, LONG_WEEKDAY, SHORT_DATE, SHORT_WEEKDAY } from './constants';

/** `value` formatted with `options`, or `value` itself when it isn't a real YYYY-MM-DD date. */
function format(value: string, options: Intl.DateTimeFormatOptions): string {
  const match = ISO_DATE.exec(value);
  if (!match) {
    return value;
  }
  const [, year, month, day] = match.map(Number) as [number, number, number, number];
  const date = new Date(Date.UTC(year, month - 1, day));
  return Number.isNaN(date.getTime()) ? value : date.toLocaleDateString(undefined, options);
}

/** A full date, for example "3 December 2026". */
export function formatDate(value: string): string {
  return format(value, LONG_DATE);
}

/** A day and short month, for example "12 Mar", for chart axes and marker titles. */
export function formatShortDate(value: string): string {
  return format(value, SHORT_DATE);
}

/** A day and long month, for example "12 March", for the week ribbon's announcements. */
export function formatDayAndMonth(value: string): string {
  return format(value, DAY_AND_MONTH);
}

/** The day of the month, for example "12". */
export function formatDayOfMonth(value: string): string {
  return format(value, DAY_OF_MONTH);
}

/** The weekday, short ("Mon") or long ("Monday"). */
export function formatWeekday(value: string, long = false): string {
  return format(value, long ? LONG_WEEKDAY : SHORT_WEEKDAY);
}
