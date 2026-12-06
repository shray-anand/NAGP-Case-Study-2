// The six Habit operations (contracts/openapi/habit.yaml).
import { HABITS_PATH } from './constants.ts';
import { request } from './http.ts';
import type { Habit, HabitListQuery, HabitPage, HabitSchemas, TeamHabitPage } from './types.ts';

/** One habit's path. */
const habitPath = (habitId: string): string => `${HABITS_PATH}/${encodeURIComponent(habitId)}`;

/** The caller's own habits and the team's shared list. */
export const habitApi = {
  listOwnHabits: (filters: HabitListQuery = {}): Promise<HabitPage> =>
    request<HabitPage>(HABITS_PATH, { query: { ...filters } }),
  createHabit: (body: HabitSchemas['CreateHabitRequest']): Promise<Habit> =>
    request<Habit>(HABITS_PATH, { method: 'POST', body }),
  listTeamHabits: (filters: Omit<HabitListQuery, 'status'> = {}): Promise<TeamHabitPage> =>
    request<TeamHabitPage>(`${HABITS_PATH}/team`, { query: { ...filters } }),
  getHabit: (habitId: string): Promise<Habit> => request<Habit>(habitPath(habitId)),
  updateHabit: (habitId: string, body: HabitSchemas['UpdateHabitRequest']): Promise<Habit> =>
    request<Habit>(habitPath(habitId), { method: 'PUT', body }),
  setHabitStatus: (habitId: string, body: HabitSchemas['SetHabitStatusRequest']): Promise<Habit> =>
    request<Habit>(`${habitPath(habitId)}/status`, { method: 'PUT', body }),
};
