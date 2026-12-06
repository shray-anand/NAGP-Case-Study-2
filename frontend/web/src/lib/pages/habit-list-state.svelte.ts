// The habit list's state (contracts/app-structure.md, specs/003 FR-030): the URL-driven filters
// with the debounced search, the page of habits, and, read once per visit, the streaks and the
// ribbon week's entries. A log replaces the entry and starts no watch, as before.
import { habitApi } from '#lib/api/habit.ts';
import type { ActivityEntry, Habit, HabitPage, HabitStatus } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { localToday } from '#lib/core/dates.ts';
import { lastPageOf, withQuery } from '#lib/core/query.ts';
import { SearchFilters } from '#lib/core/search-filters.svelte.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { DEFAULT_HABIT_STATUSES, HABIT_PAGE_SIZE, HABIT_STATUSES } from '#lib/habits/constants.ts';
import { DayLogger } from '#lib/habits/day-logger.svelte.ts';
import { readHabitFilters, writeHabitFilters } from '#lib/habits/filters.ts';
import { allEntries } from '#lib/habits/load.ts';
import { buildRibbon, ribbonDates } from '#lib/habits/ribbon.ts';
import type { HabitFilters, RibbonDay } from '#lib/habits/types.ts';
import { StreakBoard } from '#lib/streaks/board.svelte.ts';
import { loadStreaks } from '#lib/streaks/load.ts';

/** The habit list's filters, habits, streaks and logging. */
export class HabitListState extends SearchFilters<HabitFilters> {
  readonly today: string;
  readonly habits = new Area<HabitPage>();
  readonly entries = new Area<ActivityEntry[]>();
  readonly streaks: StreakBoard;

  readonly #loggers: Record<string, DayLogger> = {};

  constructor(params: QueryParams, today: string = localToday()) {
    super(readHabitFilters(params));
    this.today = today;
    this.streaks = new StreakBoard(today, () => loadStreaks(today));
  }

  /** Reads the streaks and the week's entries, once per visit. */
  start(): void {
    const [from] = ribbonDates(this.today);
    void this.streaks.load();
    void this.entries.run(() => allEntries({ from, to: this.today }));
  }

  /** The list's URL for the current filters. */
  get url(): string {
    return withQuery('/habits', writeHabitFilters(this.filters));
  }

  /** Whether any filter differs from its default, so an empty page means "no matches". */
  get filtered(): boolean {
    const { q, type, status } = this.filters;
    return q !== '' || type !== '' || status.join() !== DEFAULT_HABIT_STATUSES.join();
  }

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.habits.value);
  }

  /** Reads the page of habits for the current filters; only the latest read is kept. */
  load(): Promise<void> {
    const { q, type, status, page } = $state.snapshot(this.filters);
    return this.habits.run(
      () => habitApi.listOwnHabits({ q, activityType: type, status, page, pageSize: HABIT_PAGE_SIZE }),
      (result) => result.items.length === 0,
    );
  }

  /** Ticks or clears a status; with none left, the default statuses come back. */
  setStatus(status: HabitStatus, checked: boolean): void {
    const next = HABIT_STATUSES.filter((s) => (s === status ? checked : this.filters.status.includes(s)));
    this.filters.status = next.length > 0 ? next : [...DEFAULT_HABIT_STATUSES];
    this.filters.page = 1;
  }

  /** The habit's ribbon, or null until the week's entries are read. */
  ribbon(habit: Habit): RibbonDay[] | null {
    return this.entries.state === 'ready' ? buildRibbon(habit, this.entries.value ?? [], this.today) : null;
  }

  logger(habitId: string): DayLogger {
    this.#loggers[habitId] ??= new DayLogger({
      habitId,
      onLogged: (entry) => this.#logged(entry),
      reload: () => void this.load(),
    });
    return this.#loggers[habitId];
  }

  override dispose(): void {
    super.dispose();
    this.streaks.dispose();
  }

  #logged(entry: ActivityEntry): void {
    const others = (this.entries.value ?? []).filter(
      (e) => e.habitId !== entry.habitId || e.activityDate !== entry.activityDate,
    );
    this.entries.replace([...others, entry]);
  }
}
