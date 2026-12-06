// One independently loaded area of a page (FR-024, data-model.md §2): loading, unavailable, empty
// or ready, with its value and message. A reload keeps the last value until a new one replaces it,
// and only the latest run's result is kept, so a slow earlier load can't overwrite a newer one.
import { toMessage } from './errors.ts';
import type { AreaState, AsyncArea, DescribeError, LoadState } from './types.ts';

/** A reactive AsyncArea, for page state classes. */
export class Area<T> implements AsyncArea<T> {
  state = $state<AreaState>('loading');
  value = $state<T | null>(null);
  message = $state<string | null>(null);

  #run = 0;
  #isEmpty: ((value: T) => boolean) | undefined;

  /** Loads the area. A failure leaves it unavailable with `describe(error)` (default `toMessage`). */
  async run(
    load: () => Promise<T>,
    isEmpty?: (value: T) => boolean,
    describe: DescribeError = toMessage,
  ): Promise<void> {
    const run = ++this.#run;
    this.#isEmpty = isEmpty;
    this.state = 'loading';
    this.message = null;
    try {
      const value = await load();
      if (run === this.#run) {
        this.replace(value);
      }
    } catch (error) {
      if (run === this.#run) {
        this.state = 'unavailable';
        this.message = describe(error);
      }
    }
  }

  /** Puts a new value in place, for example after an action changed it, and re-reads the state. */
  replace(value: T): void {
    this.value = value;
    this.message = null;
    this.state = this.#isEmpty?.(value) ? 'empty' : 'ready';
  }
}

/** An area's state for a component with no empty state: an empty area is ready, with nothing in it. */
export function loadState(state: AreaState): LoadState {
  return state === 'empty' ? 'ready' : state;
}
