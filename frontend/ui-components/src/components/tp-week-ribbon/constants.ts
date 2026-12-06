// tp-week-ribbon's fixed values (R3): the day count and the marks' geometry, drawn in a 20-unit box
// sized by --tp-size-ribbon-mark.
import type { LoggedStatus } from './types';

/** The ribbon's length, matching the logging window (FR-009). */
export const RIBBON_DAYS = 7;

/** The statuses the action row logs, in button order. */
export const LOGGED_STATUSES: readonly LoggedStatus[] = ['done', 'missed'];

/** The marks' coordinate box. */
export const MARK_VIEW_BOX = '0 0 20 20';

/** The centre of the box. */
export const MARK_CENTRE = '10';

/** Done: a filled disc. */
export const DISC_RADIUS = '9';

/** Missed and not logged: a ring inside the disc's edge. */
export const RING_RADIUS = '8';

/** Not available: a small dot. */
export const DOT_RADIUS = '2.5';

/** Done's check. */
export const CHECK_PATH = 'M6 10.5l2.5 2.5L14 7.5';

/** Missed's slash. */
export const SLASH_PATH = 'M6.5 13.5l7-7';

/** The keys that select the focused day, as a button's click does. */
export const SELECT_KEYS: readonly string[] = ['Enter', ' '];
