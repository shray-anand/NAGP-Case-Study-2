// tp-leaderboard's states and columns (specs/005 contracts/ui-components.md).
import type { LeaderboardResults, LeaderboardState } from './types';

/** The states the board knows; anything else renders as ready. */
export const BOARD_STATES: readonly LeaderboardState[] = ['ready', 'loading', 'unavailable'];

/** Live results need no status line. */
export const DEFAULT_RESULTS: LeaderboardResults = 'live';

/** The figure columns an unranked row's one cell spans: complete, days and participants. */
export const FIGURE_COLUMNS = 3;
