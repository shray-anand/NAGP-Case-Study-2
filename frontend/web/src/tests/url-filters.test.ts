// Filter state <-> URL query (specs/003-habits-activity-logging data-model.md section 9, FR-030).
import { describe, expect, it } from 'vitest';
import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
import {
  readHabitFilters,
  readHistoryFilters,
  readTeamHabitFilters,
  writeHabitFilters,
  writeHistoryFilters,
  writeTeamHabitFilters,
} from '#lib/url-filters.ts';

const params = (search: string) => new URLSearchParams(search);
const TODAY = '2026-11-28';
const HABIT_ID = '0193f1a0-0000-7000-8000-000000000001';

describe('activity types', () => {
  it('lists the five types in the canonical order with their labels', () => {
    expect(ACTIVITY_TYPES).toEqual(['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition']);
    expect(Object.values(ACTIVITY_TYPE_LABELS)).toEqual(['Exercise', 'Hydration', 'Sleep', 'Mindfulness', 'Nutrition']);
    expect(activityTypeLabel('sleep')).toBe('Sleep');
    expect(activityTypeLabel('yoga')).toBe('yoga');
  });
});

describe('habit list filters', () => {
  it('defaults to active and completed, page 1, with an empty URL', () => {
    const filters = readHabitFilters(params(''));
    expect(filters).toEqual({ q: '', type: '', status: ['active', 'completed'], page: 1 });
    expect(writeHabitFilters(filters).toString()).toBe('');
  });

  it('round-trips every filter, with status repeated', () => {
    const search = 'q=walk&type=exercise&status=active&status=archived&page=3';
    const filters = readHabitFilters(params(search));
    expect(filters).toEqual({ q: 'walk', type: 'exercise', status: ['active', 'archived'], page: 3 });
    expect(writeHabitFilters(filters).toString()).toBe(search);
  });

  it('falls back to defaults for unknown values', () => {
    expect(readHabitFilters(params('type=yoga&status=deleted&page=-2'))).toEqual({
      q: '',
      type: '',
      status: ['active', 'completed'],
      page: 1,
    });
    expect(readHabitFilters(params('status=deleted&status=archived')).status).toEqual(['archived']);
  });

  it('leaves the default status set out of the URL in any order', () => {
    expect(writeHabitFilters({ q: '', type: '', status: ['completed', 'active'], page: 1 }).toString()).toBe('');
  });
});

describe('team habit filters', () => {
  it('round-trips q, type and page, and has no status', () => {
    const filters = readTeamHabitFilters(params('q=run&type=sleep&page=2&status=archived'));
    expect(filters).toEqual({ q: 'run', type: 'sleep', page: 2 });
    expect(writeTeamHabitFilters(filters).toString()).toBe('q=run&type=sleep&page=2');
  });
});

describe('history filters', () => {
  it('defaults to the last 30 days, left out of the URL', () => {
    const filters = readHistoryFilters(params(''), TODAY);
    expect(filters).toEqual({ habit: '', type: '', status: '', from: '2026-10-30', to: '2026-11-28', page: 1 });
    expect(writeHistoryFilters(filters, TODAY).toString()).toBe('');
  });

  it('round-trips every filter', () => {
    const search = `habit=${HABIT_ID}&type=hydration&status=missed&from=2026-11-01&to=2026-11-15&page=2`;
    const filters = readHistoryFilters(params(search), TODAY);
    expect(filters).toEqual({ habit: HABIT_ID, type: 'hydration', status: 'missed', from: '2026-11-01', to: '2026-11-15', page: 2 });
    expect(writeHistoryFilters(filters, TODAY).toString()).toBe(search);
  });

  it('falls back to defaults for unknown values', () => {
    expect(readHistoryFilters(params('habit=nope&status=skipped&from=2026-02-30&to=soon'), TODAY)).toEqual({
      habit: '',
      type: '',
      status: '',
      from: '2026-10-30',
      to: '2026-11-28',
      page: 1,
    });
  });
});
