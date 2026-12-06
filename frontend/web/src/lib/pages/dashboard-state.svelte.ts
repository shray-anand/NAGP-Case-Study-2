// The dashboard's state (contracts/app-structure.md): the account, today's habits with their week,
// the streaks and the joined challenges, each loaded and failing apart. A log replaces the entry,
// then watches the habit's streak and the progress of challenges of its activity type, as before.
import { identityApi } from '#lib/api/identity.ts';
import type { Account, ActivityEntry, Habit } from '#lib/api/types.ts';
import { ChallengeBoard } from '#lib/challenges/board.svelte.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { PERCENT } from '#lib/core/constants.ts';
import { localToday } from '#lib/core/dates.ts';
import { DayLogger } from '#lib/habits/day-logger.svelte.ts';
import { allEntries, allOwnHabits } from '#lib/habits/load.ts';
import { buildRibbon, ribbonDates } from '#lib/habits/ribbon.ts';
import type { RibbonDay } from '#lib/habits/types.ts';
import { session } from '#lib/session/session.svelte.ts';
import { StreakBoard } from '#lib/streaks/board.svelte.ts';
import { loadStreaks } from '#lib/streaks/load.ts';
import type { HabitWeek } from './types.ts';

/** Everything the dashboard shows and does. */
export class DashboardState {
  readonly today: string;
  readonly account = new Area<Account>();
  readonly week = new Area<HabitWeek>();
  readonly streaks: StreakBoard;
  readonly challenges: ChallengeBoard;

  /** One logger per habit. A plain record: loggers are made while the page renders. */
  readonly #loggers: Record<string, DayLogger> = {};

  constructor(today: string = localToday()) {
    this.today = today;
    this.streaks = new StreakBoard(today, () => loadStreaks(today));
    this.challenges = new ChallengeBoard(today);
  }

  /** Starts every load: the challenges follow the habits and streaks. */
  start(): void {
    void this.account.run(async () => {
      const account = await identityApi.me();
      session.setProfile(account);
      return account;
    });
    void Promise.all([this.loadWeek(), this.streaks.load()]).then(() => this.challenges.load());
  }

  /** Reads the active habits and their week; also the reload after a 409. */
  loadWeek(): Promise<void> {
    const [from] = ribbonDates(this.today);
    const read = async (): Promise<HabitWeek> => {
      const [habits, entries] = await Promise.all([allOwnHabits(['active']), allEntries({ from, to: this.today })]);
      return { habits, entries };
    };
    return this.week.run(read, (week) => week.habits.length === 0);
  }

  /** The habit's logger, made on first use. */
  logger(habitId: string): DayLogger {
    this.#loggers[habitId] ??= new DayLogger({
      habitId,
      onLogged: (entry) => this.#logged(entry),
      reload: () => void this.loadWeek(),
    });
    return this.#loggers[habitId];
  }

  /** The habit's ribbon days. */
  ribbon(habit: Habit): RibbonDay[] {
    return buildRibbon(habit, this.week.value?.entries ?? [], this.today);
  }

  /** Today's entries of the active habits: so a habit completed today never counts. */
  get todayEntries(): ActivityEntry[] {
    const habits = this.week.value?.habits ?? [];
    return (this.week.value?.entries ?? []).filter(
      (entry) => entry.activityDate === this.today && habits.some((habit) => habit.id === entry.habitId),
    );
  }

  /** The share of active habits done today, 0 to 100. */
  get donePercent(): number {
    const habits = this.week.value?.habits.length ?? 0;
    const done = this.todayEntries.filter((entry) => entry.status === 'done').length;
    return habits > 0 ? Math.round((PERCENT * done) / habits) : 0;
  }

  /** Stops every watch, on leaving the page. */
  dispose(): void {
    this.streaks.dispose();
    this.challenges.dispose();
  }

  /** The stored entry replaces the day; then the streak and challenge watches start. */
  #logged(entry: ActivityEntry): void {
    const week = this.week.value;
    if (week) {
      const others = week.entries.filter((e) => e.habitId !== entry.habitId || e.activityDate !== entry.activityDate);
      this.week.replace({ habits: week.habits, entries: [...others, entry] });
    }
    void this.streaks.watch(entry.habitId);
    this.challenges.logged(entry.activityType);
  }
}
