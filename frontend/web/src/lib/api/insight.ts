// The two Insight operations (contracts/openapi/insight.yaml). Neither takes a user identifier: own
// analytics are the caller's, and a team's are aggregates the service suppresses below 3 contributors.
import { INSIGHTS_PATH } from './constants.ts';
import { request } from './http.ts';
import type { AnalyticsQuery, MemberAnalytics, TeamAnalytics } from './types.ts';

/** The caller's own analytics and a team's aggregates. */
export const insightApi = {
  getMine: (query: AnalyticsQuery): Promise<MemberAnalytics> =>
    request<MemberAnalytics>(`${INSIGHTS_PATH}/me`, { query: { ...query } }),
  /** 403 for a team the caller may not read, the same for an unknown team. */
  getTeam: (teamId: string, query: AnalyticsQuery): Promise<TeamAnalytics> =>
    request<TeamAnalytics>(`${INSIGHTS_PATH}/teams/${encodeURIComponent(teamId)}`, { query: { ...query } }),
};
