// The leaderboard's rows for tp-leaderboard (specs/005 data-model.md section 18): the service's
// standings in its order, each with its team's name.
import type { Leaderboard } from '#lib/api/types.ts';
import { challengeMessages } from '#lib/messages/challenges.ts';
import type { TeamRef } from '#lib/api/types.ts';
import type { LeaderboardRow } from './types.ts';

/** The leaderboard's teams in the service's order, each with its name, or "Unknown team". */
export function leaderboardRows(leaderboard: Leaderboard, teams: readonly TeamRef[]): LeaderboardRow[] {
  const names = new Map(teams.map((team) => [team.id, team.name]));
  return leaderboard.teams.map((standing) => ({
    teamId: standing.teamId,
    teamName: names.get(standing.teamId) ?? challengeMessages.unknownTeam,
    ranked: standing.ranked,
    rank: standing.rank ?? null,
    percentComplete: standing.percentComplete ?? null,
    score: standing.score ?? null,
    participants: standing.participants ?? null,
  }));
}
