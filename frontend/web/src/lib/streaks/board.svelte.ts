// The streaks a page shows, and the watch after each log (specs/004 data-model.md section 11,
// clarification Q4). A failed read marks only the streaks unavailable (FR-025). A log while they
// load is watched once they arrive, following every reading, since the baseline may predate it.
import { SvelteMap, SvelteSet } from 'svelte/reactivity';
import type { Streak } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { noStreak } from './load.ts';
import { watchStreak } from './watch.ts';

/** Streaks by habit ID, with one watch per habit. */
export class StreakBoard {
  readonly area = new Area<Map<string, Streak>>();

  readonly #today: string;
  readonly #load: () => Promise<Map<string, Streak>>;
  /** One watch per habit: aborted by the next log of that habit and by dispose(). */
  readonly #watches = new SvelteMap<string, AbortController>();
  /** Habits logged while the streaks were loading. */
  readonly #awaiting = new SvelteSet<string>();

  constructor(today: string, load: () => Promise<Map<string, Streak>>) {
    this.#today = today;
    this.#load = load;
  }

  /** Reads the streaks, then watches the habits logged meanwhile. */
  async load(): Promise<void> {
    this.#awaiting.clear();
    await this.area.run(this.#load);
    const awaiting = [...this.#awaiting];
    this.#awaiting.clear();
    if (this.area.state === 'ready') {
      for (const habitId of awaiting) {
        void this.watch(habitId, true);
      }
    }
  }

  /** A habit's streak, or zeros when it has none yet. */
  get(habitId: string): Streak {
    return this.area.value?.get(habitId) ?? noStreak(habitId);
  }

  /**
   * Re-reads a habit's streak after a log until it changes. When the baseline may be out of date
   * (a watch of this habit was still running, or the list was loading during the log), the watch
   * follows every reading until its timeout, so the page ends on the latest value.
   */
  async watch(habitId: string, outdatedBaseline = false): Promise<void> {
    if (this.area.state === 'loading') {
      this.#awaiting.add(habitId);
      return;
    }
    if (this.area.state !== 'ready') {
      return;
    }
    const running = this.#watches.get(habitId);
    running?.abort();
    const watch = new AbortController();
    this.#watches.set(habitId, watch);
    const show = (value: Streak): void => {
      if (!watch.signal.aborted) {
        this.area.replace(new SvelteMap(this.area.value).set(habitId, value));
      }
    };
    const next = await watchStreak(habitId, this.get(habitId), this.#today, {
      signal: watch.signal,
      ...(outdatedBaseline || running ? { follow: show } : {}),
    });
    if (watch.signal.aborted) {
      return;
    }
    this.#watches.delete(habitId);
    show(next);
  }

  /** Stops every watch. */
  dispose(): void {
    for (const watch of this.#watches.values()) {
      watch.abort();
    }
    this.#watches.clear();
    this.#awaiting.clear();
  }
}
