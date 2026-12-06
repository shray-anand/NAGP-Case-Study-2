// tp-leaderboard's types (contracts/ui-components.md: unchanged since specs/005).

/** What the board shows: the table, a loading text, or that standings can't be read right now. */
export type LeaderboardState = 'ready' | 'loading' | 'unavailable';

/** Whether the standings can still change. */
export type LeaderboardResults = 'notStarted' | 'live' | 'provisional' | 'final';

/**
 * One team's standing as the service returns it, plus the team's display name. When `ranked` is
 * false the team has fewer than 3 participants and every figure is null (specs/005 FR-016).
 */
export interface LeaderboardRow {
  teamId: string;
  teamName: string;
  ranked: boolean;
  rank: number | null;
  percentComplete: number | null;
  score: number | null;
  participants: number | null;
}
