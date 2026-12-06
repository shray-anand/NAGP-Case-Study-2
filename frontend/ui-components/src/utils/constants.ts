// Constants shared by the library's utilities: the keys a roving-tabindex group answers
// (WAI-ARIA Authoring Practices, toolbar and grid patterns).
import type { RovingKey } from './types';

/** Keys that move to the previous item. */
export const PREVIOUS_KEYS: readonly RovingKey[] = ['ArrowLeft', 'ArrowUp'];

/** Keys that move to the next item. */
export const NEXT_KEYS: readonly RovingKey[] = ['ArrowRight', 'ArrowDown'];

/** The key that moves to the first item. */
export const FIRST_KEY: RovingKey = 'Home';

/** The key that moves to the last item. */
export const LAST_KEY: RovingKey = 'End';

/** The tabindex of the one item in a group that takes Tab focus, and of every other item. */
export const TAB_STOP = 0;
export const NOT_A_TAB_STOP = -1;

/** A calendar date written as YYYY-MM-DD. */
export const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** A full date, for example "3 December 2026". */
export const LONG_DATE: Intl.DateTimeFormatOptions = Object.freeze({
  day: 'numeric',
  month: 'long',
  year: 'numeric',
  timeZone: 'UTC',
});

/** A day and short month, for example "12 Mar". */
export const SHORT_DATE: Intl.DateTimeFormatOptions = Object.freeze({
  day: 'numeric',
  month: 'short',
  timeZone: 'UTC',
});

/** A day and long month, for example "12 March". */
export const DAY_AND_MONTH: Intl.DateTimeFormatOptions = Object.freeze({
  day: 'numeric',
  month: 'long',
  timeZone: 'UTC',
});

/** The day of the month alone, for example "12". */
export const DAY_OF_MONTH: Intl.DateTimeFormatOptions = Object.freeze({ day: 'numeric', timeZone: 'UTC' });

/** The weekday alone, short ("Mon") or long ("Monday"). */
export const SHORT_WEEKDAY: Intl.DateTimeFormatOptions = Object.freeze({ weekday: 'short', timeZone: 'UTC' });
export const LONG_WEEKDAY: Intl.DateTimeFormatOptions = Object.freeze({ weekday: 'long', timeZone: 'UTC' });
