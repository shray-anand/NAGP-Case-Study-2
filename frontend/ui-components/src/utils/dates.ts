// Calendar dates for display (specs/005-challenges-leaderboards-badges contracts/ui-components.md).

const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/**
 * A `YYYY-MM-DD` calendar date in the browser's locale, for example "3 December 2026". The date
 * is a day, not an instant, so it is read and shown in UTC and never shifts with the time zone.
 * Anything that isn't such a date is returned as it is.
 */
export function formatDate(value: string): string {
  const match = ISO_DATE.exec(value);
  if (!match) {
    return value;
  }
  const date = new Date(Date.UTC(Number(match[1]), Number(match[2]) - 1, Number(match[3])));
  if (Number.isNaN(date.getTime())) {
    return value;
  }
  return date.toLocaleDateString(undefined, { day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' });
}
