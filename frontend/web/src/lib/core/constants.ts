// Constants shared by the whole app (FR-022): HTTP statuses the app reacts to, the generic error,
// and the logging window (specs/003-habits-activity-logging research R12).
import { commonMessages } from '#lib/messages/common.ts';

/** Shown for network failures and server errors; its text lives in messages/common.ts. */
export const GENERIC_ERROR: string = commonMessages.genericError;

/** The HTTP statuses the app treats differently. */
export const HTTP_STATUS = Object.freeze({
  created: 201,
  temporaryRedirect: 307,
  noContent: 204,
  badRequest: 400,
  unauthorized: 401,
  forbidden: 403,
  notFound: 404,
  conflict: 409,
  serverError: 500,
  unavailable: 503,
});

/** How often a watch re-reads a value computed from events, and how long it keeps trying (specs/004 clarification Q4). */
export const WATCH_INTERVAL_MS = 1000;
export const WATCH_TIMEOUT_MS = 10_000;

/** The longest search text a list filter keeps (the API's limit). */
export const MAX_SEARCH_LENGTH = 80;

/** How long a list's search waits after the last keystroke. */
export const SEARCH_DELAY_MS = 250;

/** How long a page waits after a filter change before it reads again (FR-025). */
export const RELOAD_DELAY_MS = 250;

/** A habit or challenge ID as the API writes it. */
export const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** A positive whole number in a query, such as a page. */
export const WHOLE_NUMBER = /^\d+$/;

/** A whole, for percentages. */
export const PERCENT = 100;

/** How many days before today can still be logged (today and the 7 before, R12). */
export const LOGGABLE_PAST_DAYS = 7;

/** A calendar date written as YYYY-MM-DD. */
export const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})$/;

/** The characters of a YYYY-MM-DD date in an ISO timestamp. */
export const ISO_DATE_LENGTH = 10;

/** Year digits in a YYYY-MM-DD date. */
export const YEAR_DIGITS = 4;

/** The locale and format of a day's short label, for example "Wed 25 Nov". */
export const DAY_LABEL_LOCALE = 'en-GB';
export const DAY_LABEL_FORMAT: Intl.DateTimeFormatOptions = Object.freeze({
  weekday: 'short',
  day: 'numeric',
  month: 'short',
  timeZone: 'UTC',
});

/** The format of a day's long label, for example "Monday 30 November". */
export const LONG_DAY_FORMAT: Intl.DateTimeFormatOptions = Object.freeze({
  weekday: 'long',
  day: 'numeric',
  month: 'long',
  timeZone: 'UTC',
});

/** The last C0 control character and DEL: browsers strip them from URLs, so "/\t/evil" could become "//evil". */
export const LAST_CONTROL_CODE = 0x1f;
export const DELETE_CODE = 0x7f;
