// Types shared by the whole app (FR-024, specs/009-ui-makeover-standards data-model.md §2).
import type { ActivityType } from '#lib/api/types.ts';

/** The state of one independently loaded part of a page. */
export type AreaState = 'loading' | 'unavailable' | 'empty' | 'ready';

/** What the filter readers need from a query: SvelteKit's `page.url.searchParams` is read-only. */
export type QueryParams = Pick<URLSearchParams, 'get' | 'getAll'>;

/** The states of the components that have no empty state (tp-streak, tp-progress-card, tp-leaderboard). */
export type LoadState = Exclude<AreaState, 'empty'>;

/** Turns a failed load into the text to show; `toMessage` unless a page needs its own wording. */
export type DescribeError = (error: unknown) => string;

/** One area's load state, value and message (data-model.md §2). */
export interface AsyncArea<T> {
  /** Where the area is: loading, unavailable, empty or ready. */
  readonly state: AreaState;
  /** The last value loaded; kept while a reload runs. */
  readonly value: T | null;
  /** Why the area is unavailable, or null. */
  readonly message: string | null;
  /** Loads the area; `isEmpty` turns a loaded value into the empty state. */
  run(load: () => Promise<T>, isEmpty?: (value: T) => boolean, describe?: DescribeError): Promise<void>;
}

/** The fields of an RFC 9457 problem the app reads. */
export interface ProblemFields {
  status: number;
  detail: string;
  fieldErrors: Record<string, string[]>;
  correlationId: string | null;
}

/** The timing and stop options every watch takes. */
export interface WatchOptions {
  /** Time between readings. Default WATCH_INTERVAL_MS. */
  intervalMs?: number;
  /** When to give up and resolve with the last reading. Default WATCH_TIMEOUT_MS. */
  timeoutMs?: number;
  /** Stops the watch at once; it then resolves with `previous`. */
  signal?: AbortSignal;
}

/** One watch: what to read, when a reading counts as a change, and the options. */
export interface WatchPlan<T> extends WatchOptions {
  read: () => Promise<T>;
  changed: (reading: T, previous: T) => boolean;
  /** Follow mode: pass every reading here and resolve at the timeout instead of at a change. */
  follow?: (reading: T) => void;
}

/** One field's errors in a tp-form-layout summary (contracts/ui-components.md). */
export type { FormError } from '@teampulse/ui-components/types/tp-form-layout/types';

/** The filters every searchable list has: the search text, the activity type and the page. */
export interface SearchFilterFields {
  q: string;
  type: ActivityType | '';
  page: number;
}

/** One page of a list as the API returns it. */
export interface PageCounts {
  total: number;
  pageSize: number;
}

/** Pager's properties: its name, where the list is, and how to move. */
export interface PagerProps {
  label: string;
  page: number;
  last: number;
  /** "Page 2 of 3 · 45 habits". */
  summary: string;
  onturn: (by: number) => void;
}

/** AreaRetry's properties: why the area is missing, and how to load it again. */
export interface AreaRetryProps {
  text: string;
  onretry: () => void;
}
