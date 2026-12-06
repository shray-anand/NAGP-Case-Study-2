// The week ribbon's days (specs/009-ui-makeover-standards data-model.md section 1): dates, statuses
// from entries, the logging window and the band, including a run that started before the window.
import { describe, expect, it } from 'vitest';
import type { ActivityEntry, Habit } from '#lib/api/types.ts';
import { buildRibbon, ribbonDates } from '#lib/habits/ribbon.ts';
import type { RibbonStatus } from '#lib/habits/types.ts';
import { CREATED_LONG_AGO, CREATED_YESTERDAY, RIBBON_TODAY as today } from './constants.ts';
import { entry, habit } from './support.ts';

const dates = ribbonDates(today);
const [first, second, third, , , sixth] = dates as [string, string, string, string, string, string, string];

/** A habit created long ago, with `overrides`. */
const ownHabit = (overrides: Record<string, unknown> = {}): Habit =>
  habit({ createdAt: new Date(CREATED_LONG_AGO).toISOString(), ...overrides }) as Habit;

/** Entries for habit-1 with these statuses by date. */
const entries = (statuses: Record<string, RibbonStatus>): ActivityEntry[] =>
  Object.entries(statuses).map(
    ([activityDate, status]) => entry({ id: activityDate, activityDate, status }) as ActivityEntry,
  );

/** The bands of a week where `done` days are done. */
const bands = (done: readonly string[]): string[] =>
  buildRibbon(ownHabit(), entries(Object.fromEntries(done.map((day) => [day, 'done']))), today).map((day) => day.band);

describe('ribbonDates and buildRibbon', () => {
  it('covers today and the six days before, oldest first, with only the last day today', () => {
    const days = buildRibbon(ownHabit(), [], today);
    expect(days.map((day) => day.date)).toEqual(dates);
    expect(dates.at(-1)).toBe(today);
    expect(days.filter((day) => day.isToday).map((day) => day.date)).toEqual([today]);
  });

  it('takes each status from the habit own entries, and unlogged where there is none', () => {
    const other = entry({ id: 'other', habitId: 'habit-2', activityDate: second, status: 'done' }) as ActivityEntry;
    const days = buildRibbon(ownHabit(), [...entries({ [first]: 'done', [today]: 'missed' }), other], today);
    expect(days.map((day) => day.status)).toEqual([
      'done',
      'unlogged',
      'unlogged',
      'unlogged',
      'unlogged',
      'unlogged',
      'missed',
    ]);
  });

  it('lets every day of an active habit created long ago be logged', () => {
    expect(buildRibbon(ownHabit(), [], today).every((day) => day.selectable)).toBe(true);
  });

  it('lets a habit created yesterday be logged for yesterday and today only, never the day before', () => {
    const days = buildRibbon(ownHabit({ createdAt: new Date(CREATED_YESTERDAY).toISOString() }), [], today);
    expect(days.filter((day) => day.selectable).map((day) => day.date)).toEqual([sixth, today]);
  });

  it.each(['completed', 'archived'])('lets no day of a %s habit be logged, keeping its statuses', (status) => {
    const days = buildRibbon(ownHabit({ status }), entries({ [today]: 'done' }), today);
    expect(days.some((day) => day.selectable)).toBe(false);
    expect(days.at(-1)?.status).toBe('done');
  });

  it('leaves a single done day without a band', () => {
    expect(bands([third])).toEqual(['none', 'none', 'none', 'none', 'none', 'none', 'none']);
  });

  it('bands a run of two as start and end', () => {
    expect(bands([sixth, today])).toEqual(['none', 'none', 'none', 'none', 'none', 'start', 'end']);
  });

  it('bands a full week as one run', () => {
    expect(bands(dates)).toEqual(['start', 'middle', 'middle', 'middle', 'middle', 'middle', 'end']);
  });

  it('cuts a run that started before the window at its first day: start when the next day is done', () => {
    expect(bands([first, second])).toEqual(['start', 'end', 'none', 'none', 'none', 'none', 'none']);
  });

  it('cuts a run that started before the window at its first day: none when the next day is not done', () => {
    expect(bands([first, third])).toEqual(['none', 'none', 'none', 'none', 'none', 'none', 'none']);
  });
});
