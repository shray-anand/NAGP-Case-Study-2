// The challenge list's state (contracts/app-structure.md, specs/005 FR-025, data-model.md section
// 18): the URL-driven filters and the page of challenges. A filter change re-reads after a short
// pause, the first read doesn't wait, a stale answer is dropped, and an impossible range reads nothing.
import { challengeApi } from '#lib/api/challenge.ts';
import type { ChallengePage, ChallengeStatus } from '#lib/api/types.ts';
import { CHALLENGE_PAGE_SIZE, CHALLENGE_STATUSES, DEFAULT_CHALLENGE_STATUSES } from '#lib/challenges/constants.ts';
import { readChallengeFilters, writeChallengeFilters } from '#lib/challenges/filters.ts';
import type { ChallengeFilters } from '#lib/challenges/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { localToday } from '#lib/core/dates.ts';
import { lastPageOf, withQuery } from '#lib/core/query.ts';
import { ReloadSchedule } from '#lib/core/reload.ts';
import type { QueryParams } from '#lib/core/types.ts';

/** The challenge list's filters and challenges. */
export class ChallengeListState {
  readonly today: string;
  filters = $state() as ChallengeFilters;
  readonly challenges = new Area<ChallengePage>();

  readonly #reloads = new ReloadSchedule();

  constructor(params: QueryParams, today: string = localToday()) {
    this.today = today;
    this.filters = readChallengeFilters(params);
  }

  /** The list's URL for the current filters. */
  get url(): string {
    return withQuery('/challenges', writeChallengeFilters(this.filters));
  }

  /** Whether the range ends before it starts: the list isn't read, and the To field says why. */
  get rangeInvalid(): boolean {
    const { from, to } = this.filters;
    return from !== '' && to !== '' && to < from;
  }

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.challenges.value);
  }

  /** Reads the list for the current filters: at once the first time, then after a pause. */
  schedule(): void {
    this.#reloads.schedule(() => void this.load());
  }

  /** Reads the list now; only the latest read is kept. */
  load(): Promise<void> {
    const { status, activityType, from, to, page } = $state.snapshot(this.filters);
    if (this.rangeInvalid) {
      return Promise.resolve();
    }
    const query = { today: this.today, status, activityType, from, to, page, pageSize: CHALLENGE_PAGE_SIZE };
    return this.challenges.run(
      () => challengeApi.list(query),
      (result) => result.items.length === 0,
    );
  }

  /** Ticks or clears a status; with none left, the default statuses come back. */
  setStatus(status: ChallengeStatus, checked: boolean): void {
    const next = CHALLENGE_STATUSES.filter((s) => (s === status ? checked : this.filters.status.includes(s)));
    this.change({ status: next.length > 0 ? next : [...DEFAULT_CHALLENGE_STATUSES] });
  }

  /** Changes filters; any change but the page's goes back to the first page. */
  change(changes: Partial<ChallengeFilters>): void {
    Object.assign(this.filters, changes, { page: changes.page ?? 1 });
  }

  /** Stops a pending re-read, on leaving the page. */
  dispose(): void {
    this.#reloads.dispose();
  }
}
