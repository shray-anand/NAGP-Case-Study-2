// The habit page's state (contracts/app-structure.md, specs/003 contracts/web-routes.md, specs/004
// FR-023 to FR-025): the habit, and for its owner the week, the streak, the edit form and the status
// changes, each failing apart. A log replaces the entry, then watches the streak, as before.
import { SvelteMap } from 'svelte/reactivity';
import { habitApi } from '#lib/api/habit.ts';
import { trackingApi } from '#lib/api/tracking.ts';
import type { ActivityEntry, Habit } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { localToday } from '#lib/core/dates.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { DayLogger } from '#lib/habits/day-logger.svelte.ts';
import { HabitEditor } from '#lib/habits/editor.svelte.ts';
import { allEntries } from '#lib/habits/load.ts';
import { buildRibbon, ribbonDates } from '#lib/habits/ribbon.ts';
import type { ClosingStatus, RibbonDay } from '#lib/habits/types.ts';
import { habitMessages as m } from '#lib/messages/habits.ts';
import { StreakBoard } from '#lib/streaks/board.svelte.ts';

/** One habit's page: what it shows and every action on it. */
export class HabitDetailState {
  readonly today: string;
  readonly habitId: string;
  readonly habit = new Area<Habit>();
  /** The habit doesn't exist or isn't shared with the caller (a 404 says no more, FR-012 of specs/003). */
  notFound = $state(false);
  readonly entries = new Area<ActivityEntry[]>();
  readonly streaks: StreakBoard;
  readonly editor = new HabitEditor();
  readonly logger: DayLogger;
  /** The status change the confirmation dialog asks about, or null when it's closed. */
  confirming = $state<ClosingStatus | null>(null);

  constructor(habitId: string, today: string = localToday()) {
    this.habitId = habitId;
    this.today = today;
    this.streaks = new StreakBoard(today, async () => {
      const streak = await trackingApi.getStreak(habitId, today);
      return new SvelteMap([[habitId, streak]]);
    });
    this.logger = new DayLogger({
      habitId,
      onLogged: (entry) => this.#logged(entry),
      reload: () => void this.load(),
    });
  }

  /** Reads the habit; for its owner, then the week and the streak. Also the reload after a 409. */
  async load(): Promise<void> {
    this.streaks.dispose();
    const describe = (error: unknown): string => {
      this.notFound = hasStatus(error, HTTP_STATUS.notFound);
      return this.notFound ? m.notFound : toMessage(error);
    };
    this.notFound = false;
    await this.habit.run(() => habitApi.getHabit(this.habitId), undefined, describe);
    const habit = this.habit.value;
    if (this.habit.state === 'ready' && habit) {
      this.editor.reset(habit);
      if (habit.ownedByCaller) {
        const [from] = ribbonDates(this.today);
        await Promise.all([
          this.entries.run(() => allEntries({ habitId: habit.id, from, to: this.today })),
          this.streaks.load(),
        ]);
      }
    }
  }

  /** The week's ribbon, or null until its entries are read. */
  get ribbon(): RibbonDay[] | null {
    const habit = this.habit.value;
    return habit && this.entries.state === 'ready' ? buildRibbon(habit, this.entries.value ?? [], this.today) : null;
  }

  /** Saves the edit form. */
  async save(): Promise<void> {
    const habit = this.habit.value;
    const saved = habit ? await this.editor.save(habit) : null;
    if (saved) {
      this.habit.replace(saved);
    }
  }

  /** Opens the confirmation for completing or archiving. */
  ask(status: ClosingStatus): void {
    this.confirming = status;
  }

  /** Closes the confirmation without changing anything. */
  cancel(): void {
    this.confirming = null;
  }

  /** Makes the confirmed status change. */
  async confirm(): Promise<void> {
    const habit = this.habit.value;
    const status = this.confirming;
    this.confirming = null;
    const saved = habit && status ? await this.editor.close(habit, status) : null;
    if (saved) {
      this.habit.replace(saved);
    }
  }

  /** Stops the streak watch, on leaving the page. */
  dispose(): void {
    this.streaks.dispose();
  }

  /** The stored entry replaces the day; then the streak watch starts. */
  #logged(entry: ActivityEntry): void {
    const others = (this.entries.value ?? []).filter((e) => e.activityDate !== entry.activityDate);
    this.entries.replace([...others, entry]);
    void this.streaks.watch(entry.habitId);
  }
}
