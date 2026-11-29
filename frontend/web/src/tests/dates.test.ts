// Calendar days and the app-side logging window (specs/003-habits-activity-logging research R12).
import { describe, expect, it } from 'vitest';
import { addDays, dayLabel, isIsoDate, localToday, loggableDays, toIsoDate } from '#lib/dates.ts';

/** An ISO timestamp for a local wall-clock time, so the tests hold in any time zone. */
const local = (year: number, month: number, day: number, hour = 12, minute = 0) =>
  new Date(year, month - 1, day, hour, minute).toISOString();

describe('localToday', () => {
  it('is the local calendar date, just after and just before midnight', () => {
    expect(localToday(new Date(2026, 10, 28, 0, 1))).toBe('2026-11-28');
    expect(localToday(new Date(2026, 10, 28, 23, 59))).toBe('2026-11-28');
  });

  it('pads months and days', () => {
    expect(toIsoDate(new Date(2027, 0, 5, 9))).toBe('2027-01-05');
  });
});

describe('addDays', () => {
  it('crosses month and year ends', () => {
    expect(addDays('2026-11-30', 1)).toBe('2026-12-01');
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(addDays('2027-01-01', -1)).toBe('2026-12-31');
    expect(addDays('2028-03-01', -1)).toBe('2028-02-29');
  });
});

describe('isIsoDate', () => {
  it('accepts real dates only', () => {
    expect(isIsoDate('2026-11-28')).toBe(true);
    expect(isIsoDate('2026-02-30')).toBe(false);
    expect(isIsoDate('2026-1-5')).toBe(false);
    expect(isIsoDate('yesterday')).toBe(false);
  });
});

describe('loggableDays', () => {
  it('offers today and the 7 days before, oldest first, for an older habit', () => {
    expect(loggableDays(local(2026, 10, 1), '2026-11-28')).toEqual([
      '2026-11-21',
      '2026-11-22',
      '2026-11-23',
      '2026-11-24',
      '2026-11-25',
      '2026-11-26',
      '2026-11-27',
      '2026-11-28',
    ]);
  });

  it('offers only today for a habit created today', () => {
    expect(loggableDays(local(2026, 11, 28, 0, 5), '2026-11-28')).toEqual(['2026-11-28']);
  });

  it('starts at the local creation date, even when created just before midnight', () => {
    expect(loggableDays(local(2026, 11, 25, 23, 59), '2026-11-28')).toEqual([
      '2026-11-25',
      '2026-11-26',
      '2026-11-27',
      '2026-11-28',
    ]);
  });

  it('crosses a month end', () => {
    const days = loggableDays(local(2026, 1, 1), '2026-12-03');
    expect(days[0]).toBe('2026-11-26');
    expect(days.at(-1)).toBe('2026-12-03');
  });

  it('crosses a year end', () => {
    const days = loggableDays(local(2026, 12, 30, 8), '2027-01-02');
    expect(days).toEqual(['2026-12-30', '2026-12-31', '2027-01-01', '2027-01-02']);
  });
});

describe('dayLabel', () => {
  it('names today and yesterday, and dates otherwise', () => {
    expect(dayLabel('2026-11-28', '2026-11-28')).toBe('Today');
    expect(dayLabel('2026-11-27', '2026-11-28')).toBe('Yesterday');
    expect(dayLabel('2026-11-25', '2026-11-28')).toBe('Wed 25 Nov');
  });
});
