// The challenge pages' types (specs/005-challenges-leaderboards-badges data-model.md section 18).
import type { ActivityType, Challenge, ChallengeStatus, Leaderboard, Progress } from '#lib/api/types.ts';
import type { Area } from '#lib/core/area.svelte.ts';
import type { WatchOptions } from '#lib/core/types.ts';
import type { ChallengeDetailState } from '#lib/pages/challenge-detail-state.svelte.ts';
import type { ChallengeListState } from '#lib/pages/challenge-list-state.svelte.ts';

/** What tp-leaderboard shows per team: the service's standing plus the team's name. */
export interface LeaderboardRow {
  teamId: string;
  teamName: string;
  ranked: boolean;
  rank: number | null;
  percentComplete: number | null;
  score: number | null;
  participants: number | null;
}

/** Options for watchProgress. */
export type WatchProgressOptions = WatchOptions;

/** One joined challenge on the dashboard: its own progress and its standing, loaded apart. */
export interface ChallengeCard {
  challenge: Challenge;
  progress: Area<Progress>;
  standing: Area<LeaderboardRow[]>;
}

/** `/challenges`: repeatable status, type, from, to, page. */
export interface ChallengeFilters {
  status: ChallengeStatus[];
  activityType: ActivityType | '';
  from: string;
  to: string;
  page: number;
}

/** ChallengeFilterForm's properties: the list whose filters it edits. */
export interface ChallengeFilterFormProps {
  list: ChallengeListState;
}

/** ChallengeListItem's properties: one challenge of the list. */
export interface ChallengeListItemProps {
  challenge: Challenge;
}

/** A challenge's standings with each team's name, as the challenge page shows them. */
export interface LeaderboardView {
  board: Leaderboard;
  rows: LeaderboardRow[];
}

/** ChallengeJoin's properties: the challenge page's state. */
export interface ChallengeJoinProps {
  detail: ChallengeDetailState;
}

/** ChallengeTag's properties: a challenge's status, or that the member has joined it. */
export interface ChallengeTagProps {
  kind: ChallengeStatus | 'joined';
}
