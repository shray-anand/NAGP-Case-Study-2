// Every team, for the registration page and the admin filters: reads all pages of
// GET /api/identity/teams, 100 at a time.
import { identityApi, type Schemas } from './api/client.ts';

export type TeamRef = Schemas['TeamRef'];

const PAGE_SIZE = 100;

export async function allTeams(): Promise<TeamRef[]> {
  const teams: TeamRef[] = [];
  for (let page = 1; ; page++) {
    const result = await identityApi.listTeams(page, PAGE_SIZE);
    teams.push(...result.items);
    if (result.items.length === 0 || teams.length >= result.total) {
      return teams;
    }
  }
}
