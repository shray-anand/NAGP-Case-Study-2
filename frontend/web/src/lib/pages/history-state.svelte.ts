// The activity history's state (contracts/app-structure.md, specs/003 US4, research R13): the
// URL-driven filters, the page of entries, and the names of the member's habits in every status,
// which Event Tracking doesn't hold. A range the service refuses shows its own message.
import { trackingApi } from '#lib/api/tracking.ts';
import type { ActivityEntryPage, Habit } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { localToday } from '#lib/core/dates.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { lastPageOf, withQuery } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { HABIT_PAGE_SIZE, HABIT_STATUSES } from '#lib/habits/constants.ts';
import { readHistoryFilters, writeHistoryFilters } from '#lib/habits/filters.ts';
import { allOwnHabits } from '#lib/habits/load.ts';
import type { HistoryFilters } from '#lib/habits/types.ts';

/** The history's filters, entries and habit names. */
export class HistoryState {
  readonly today: string;
  filters = $state() as HistoryFilters;
  readonly entries = new Area<ActivityEntryPage>();
  readonly habits = new Area<Habit[]>();
  /** The service's message for a refused range (a 400), or null. */
  rangeError = $state<string | null>(null);

  constructor(params: QueryParams, today: string = localToday()) {
    this.today = today;
    this.filters = readHistoryFilters(params, today);
  }

  /** Reads the habit names once per visit; without them the entries still show. */
  start(): void {
    void this.habits.run(() => allOwnHabits(HABIT_STATUSES));
  }

  /** The history's URL for the current filters. */
  get url(): string {
    return withQuery('/habits/history', writeHistoryFilters(this.filters, this.today));
  }

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.entries.value);
  }

  /** A habit's name, once the names are read. */
  nameOf(habitId: string): string | undefined {
    return this.habits.value?.find((habit) => habit.id === habitId)?.name;
  }

  /** Changes filters; any change but the page's goes back to the first page. */
  change(changes: Partial<HistoryFilters>): void {
    Object.assign(this.filters, changes, { page: changes.page ?? 1 });
  }

  /** Reads the page of entries for the current filters; only the latest read is kept. */
  load(): Promise<void> {
    const { habit, type, status, from, to, page } = $state.snapshot(this.filters);
    this.rangeError = null;
    const describe = (error: unknown): string => {
      if (hasStatus(error, HTTP_STATUS.badRequest)) {
        const messages = Object.values(error.fieldErrors).flat();
        this.rangeError = messages.filter((message, index) => messages.indexOf(message) === index).join(' ');
        return this.rangeError;
      }
      return toMessage(error);
    };
    const query = {
      habitId: habit || undefined,
      activityType: type,
      status,
      from,
      to,
      page,
      pageSize: HABIT_PAGE_SIZE,
    };
    return this.entries.run(
      () => trackingApi.listEntries(query),
      (result) => result.items.length === 0,
      describe,
    );
  }
}
