// A searchable list's filters (specs/003 data-model.md section 9, FR-030): the search box, whose
// text reaches the filter after a pause, the activity type and the page. Each list's state class
// extends it with its own filters and loads; the page writes the filters to the URL.
import type { ActivityType } from '#lib/api/types.ts';
import { SEARCH_DELAY_MS } from './constants.ts';
import type { SearchFilterFields } from './types.ts';

/** The filters and the search box's text. */
export class SearchFilters<F extends SearchFilterFields> {
  filters = $state() as F;
  /** The search box's text, ahead of the debounced filter. */
  search = $state('');

  #searchTimer: ReturnType<typeof setTimeout> | undefined;

  constructor(filters: F) {
    this.filters = filters;
    this.search = filters.q;
  }

  /** Types in the search box; the filter follows after a pause, from the first page. */
  setSearch(value: string): void {
    this.search = value;
    clearTimeout(this.#searchTimer);
    this.#searchTimer = setTimeout(() => {
      this.filters.q = value.trim();
      this.filters.page = 1;
    }, SEARCH_DELAY_MS);
  }

  /** Picks an activity type, or all with ''; back to the first page. */
  setType(value: string): void {
    this.filters.type = value as ActivityType | '';
    this.filters.page = 1;
  }

  /** Moves `by` pages. */
  turn(by: number): void {
    this.filters.page += by;
  }

  /** Stops a pending search, on leaving the page. */
  dispose(): void {
    clearTimeout(this.#searchTimer);
  }
}
