// The team's shared habits (contracts/app-structure.md, specs/003 US5, FR-030): the URL-driven
// search, type and page, and one page of habits. A member sees a teammate's habit, never their
// daily entries (constitution I).
import { habitApi } from '#lib/api/habit.ts';
import type { TeamHabitPage } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { lastPageOf, withQuery } from '#lib/core/query.ts';
import { SearchFilters } from '#lib/core/search-filters.svelte.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { HABIT_PAGE_SIZE } from '#lib/habits/constants.ts';
import { readTeamHabitFilters, writeTeamHabitFilters } from '#lib/habits/filters.ts';
import type { TeamHabitFilters } from '#lib/habits/types.ts';

/** The team list's filters and habits. */
export class TeamHabitsState extends SearchFilters<TeamHabitFilters> {
  readonly habits = new Area<TeamHabitPage>();

  constructor(params: QueryParams) {
    super(readTeamHabitFilters(params));
  }

  /** The list's URL for the current filters. */
  get url(): string {
    return withQuery('/habits/team', writeTeamHabitFilters(this.filters));
  }

  /** Whether a filter is set, so an empty page means "no matches". */
  get filtered(): boolean {
    return this.filters.q !== '' || this.filters.type !== '';
  }

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.habits.value);
  }

  /** Reads the page of habits for the current filters; only the latest read is kept. */
  load(): Promise<void> {
    const { q, type, page } = $state.snapshot(this.filters);
    return this.habits.run(
      () => habitApi.listTeamHabits({ q, activityType: type, page, pageSize: HABIT_PAGE_SIZE }),
      (result) => result.items.length === 0,
    );
  }
}
