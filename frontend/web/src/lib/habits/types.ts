// The habit pages' types (specs/009-ui-makeover-standards data-model.md sections 1 and 3).
import type { Snippet } from 'svelte';
import type {
  ActivityEntry,
  ActivityType,
  EntryStatus,
  Habit,
  HabitStatus,
  Streak,
  Visibility,
} from '#lib/api/types.ts';
import type { LoadState } from '#lib/core/types.ts';
import type { HabitDetailState } from '#lib/pages/habit-detail-state.svelte.ts';
import type { HistoryState } from '#lib/pages/history-state.svelte.ts';
import type { DayLogger } from './day-logger.svelte.ts';
import type { RibbonDay } from '@teampulse/ui-components/types/tp-week-ribbon/types';

export type {
  LoggedStatus,
  RibbonBand,
  RibbonDay,
  RibbonLogDetail,
  RibbonStatus,
} from '@teampulse/ui-components/types/tp-week-ribbon/types';

/** One log request, kept so Retry can repeat it. */
export interface LogAttempt {
  day: string;
  status: EntryStatus;
}

/** What a page's state gives each habit's `DayLogger`. */
export interface DayLoggerOptions {
  habitId: string;
  /** Called once with the stored entry after a 2xx. */
  onLogged: (entry: ActivityEntry) => void;
  /** Called after a 409 with the problem's detail: the page reloads the habit. */
  reload: (detail: string) => void;
}

/** HabitWeekCard's properties: one habit with its streak and week, logged through its DayLogger. */
export interface HabitWeekCardProps {
  habit: Habit;
  /** The week; null until its entries are read, which leaves the ribbon out. */
  days: RibbonDay[] | null;
  streak: Streak;
  streakState: LoadState;
  logger: DayLogger;
  /** Shows the habit's description in the card (the habit list). */
  showDescription?: boolean;
}

/** What HabitFilterForm edits: a list's search text and activity type, and its statuses if any. */
export interface HabitFilterTarget {
  search: string;
  filters: { type: ActivityType | ''; status?: readonly HabitStatus[] };
  setSearch(value: string): void;
  setType(value: string): void;
}

/** HabitFilterForm's properties: the list whose filters it edits and the form's name. */
export interface HabitFilterFormProps {
  list: HabitFilterTarget;
  label: string;
  /** Ticks or clears a status; the status filter shows only when this is given. */
  onstatus?: (status: HabitStatus, checked: boolean) => void;
}

/** `/habits`: q, type, repeatable status, page. */
export interface HabitFilters {
  q: string;
  type: ActivityType | '';
  status: HabitStatus[];
  page: number;
}

/** `/habits/team`: q, type, page. The team list always shows active and completed habits. */
export interface TeamHabitFilters {
  q: string;
  type: ActivityType | '';
  page: number;
}

/** `/habits/history`: habit, type, status, from, to, page. */
export interface HistoryFilters {
  habit: string;
  type: ActivityType | '';
  status: EntryStatus | '';
  from: string;
  to: string;
  page: number;
}

/** A day range, from and to inclusive. */
export interface DayRange {
  from: string;
  to: string;
}

/** The statuses a member can move a habit to from its page. */
export type ClosingStatus = Exclude<HabitStatus, 'active'>;

/** The habit page's components' properties: the page state they read and act on. */
export interface HabitDetailProps {
  detail: HabitDetailState;
}

/** The fields the new-habit and edit forms share, with a 400's errors by field. */
export interface HabitFieldValues {
  name: string;
  description: string;
  visibility: Visibility;
  fieldErrors: Record<string, string[]>;
}

/** HabitFields' properties: the values it binds and the activity type field between them. */
export interface HabitFieldsProps {
  fields: HabitFieldValues;
  activityType: Snippet;
}

/** HistoryFilterForm's properties: the history whose filters it edits. */
export interface HistoryFilterFormProps {
  history: HistoryState;
}
