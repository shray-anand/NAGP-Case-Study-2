// The Event Tracking operations (contracts/openapi/tracking.yaml): entries and streaks.
import { TRACKING_PATH } from './constants.ts';
import { request } from './http.ts';
import type {
  ActivityEntry,
  ActivityEntryPage,
  EntryListQuery,
  Streak,
  StreakListQuery,
  StreakPage,
  TrackingSchemas,
} from './types.ts';

/** One habit's path under Event Tracking. */
const habitPath = (habitId: string): string => `${TRACKING_PATH}/habits/${encodeURIComponent(habitId)}`;

/** Logging a day, the entry history and streaks: always the caller's own. */
export const trackingApi = {
  logActivity: (
    habitId: string,
    activityDate: string,
    body: TrackingSchemas['LogActivityRequest'],
  ): Promise<ActivityEntry> =>
    request<ActivityEntry>(`${habitPath(habitId)}/entries/${encodeURIComponent(activityDate)}`, {
      method: 'PUT',
      body,
    }),
  listEntries: (filters: EntryListQuery = {}): Promise<ActivityEntryPage> =>
    request<ActivityEntryPage>(`${TRACKING_PATH}/entries`, { query: { ...filters } }),
  /** One habit's streak for the caller. Zeros when there is no streak data (specs/004 FR-023). */
  getStreak: (habitId: string, today: string): Promise<Streak> =>
    request<Streak>(`${habitPath(habitId)}/streak`, { query: { today } }),
  /** One page of the caller's streaks. A habit that isn't listed has no streak yet. */
  listStreaks: (query: StreakListQuery): Promise<StreakPage> =>
    request<StreakPage>(`${TRACKING_PATH}/streaks`, { query: { ...query } }),
};
