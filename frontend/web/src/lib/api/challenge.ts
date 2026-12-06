// The eight Challenge operations (contracts/openapi/challenge.yaml). Nothing here takes a user
// identifier: joined, progress and badges are the caller's.
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { CHALLENGES_PATH } from './constants.ts';
import { exchange, request } from './http.ts';
import type {
  BadgeCollection,
  Challenge,
  ChallengeListQuery,
  ChallengePage,
  CreateChallengeRequest,
  Enrollment,
  JoinResult,
  Leaderboard,
  Progress,
} from './types.ts';

/** One challenge's path. */
const challengePath = (challengeId: string): string => `${CHALLENGES_PATH}/${encodeURIComponent(challengeId)}`;

/** Challenges, joining, progress, the leaderboard and badges. */
export const challengeApi = {
  list: ({ joined, ...query }: ChallengeListQuery): Promise<ChallengePage> =>
    request<ChallengePage>(CHALLENGES_PATH, {
      query: { ...query, joined: joined === undefined ? undefined : String(joined) },
    }),
  /** Administrators only. `today` is the administrator's local date: the start can't be before it. */
  create: (body: CreateChallengeRequest, today: string): Promise<Challenge> =>
    request<Challenge>(CHALLENGES_PATH, { method: 'POST', body, query: { today } }),
  get: (challengeId: string, today: string): Promise<Challenge> =>
    request<Challenge>(challengePath(challengeId), { query: { today } }),
  /** Administrators only. 409 once anyone has joined. */
  remove: (challengeId: string): Promise<void> => request<void>(challengePath(challengeId), { method: 'DELETE' }),
  /** Joins as a member of the caller's team. `created` is false when the caller had already joined (200). */
  join: async (challengeId: string, today: string): Promise<JoinResult> => {
    const { status, body } = await exchange<Enrollment>(`${challengePath(challengeId)}/enrollment`, {
      method: 'PUT',
      query: { today },
    });
    return { enrollment: body, created: status === HTTP_STATUS.created };
  },
  /** The caller's own progress. Zeros when not joined or not processed yet. */
  getProgress: (challengeId: string): Promise<Progress> => request<Progress>(`${challengePath(challengeId)}/progress`),
  getLeaderboard: (challengeId: string, today: string): Promise<Leaderboard> =>
    request<Leaderboard>(`${challengePath(challengeId)}/leaderboard`, { query: { today } }),
  /** Every badge in display order, with the caller's earned dates. */
  getBadges: (): Promise<BadgeCollection> => request<BadgeCollection>(`${CHALLENGES_PATH}/badges`),
};
