// tp-week-ribbon's default text (R4): the app may pass its own through properties.
import type { RibbonStatusLabels } from './types';

/** English defaults. */
export const weekRibbonMessages = Object.freeze({
  done: 'Done',
  missed: 'Missed',
  retry: 'Retry',
  today: 'Today',
  unavailable: 'Not available',
  statuses: Object.freeze({ done: 'done', missed: 'missed', unlogged: 'not logged' }) as RibbonStatusLabels,
  /** A day as announced, for example "Monday 30 November, done". */
  day: (weekday: string, date: string, status: string): string => `${weekday} ${date}, ${status}`,
  /** The day with a note, such as "Today" or "Not available". */
  withNote: (day: string, note: string): string => `${day}, ${note}`,
  /** The action row's name: the habit and the day it logs, for example "Drink water, Today". */
  actions: (label: string, day: string): string => `${label}, ${day}`,
});
