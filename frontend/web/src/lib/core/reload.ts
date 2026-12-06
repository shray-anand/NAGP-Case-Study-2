// A filtered page's re-read schedule (FR-025, specs/006 data-model.md section 14): the first read
// starts at once, and each later filter change reads again after a short pause, so a burst of
// changes reads once.
import { RELOAD_DELAY_MS } from './constants.ts';

/** When a page's filtered reads run. */
export class ReloadSchedule {
  #timer: ReturnType<typeof setTimeout> | undefined;
  #started = false;

  /** Runs `read` now the first time, then after RELOAD_DELAY_MS, replacing a read still waiting. */
  schedule(read: () => void): void {
    clearTimeout(this.#timer);
    if (this.#started) {
      this.#timer = setTimeout(read, RELOAD_DELAY_MS);
    } else {
      this.#started = true;
      read();
    }
  }

  /** Drops a read still waiting, on leaving the page. */
  dispose(): void {
    clearTimeout(this.#timer);
  }
}
