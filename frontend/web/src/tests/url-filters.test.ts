// Filter state <-> URL query (specs/003-habits-activity-logging data-model.md section 9, FR-030).
import { describe, expect, it } from 'vitest';
import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
import {
  CHALLENGE_STATUSES,
  DEFAULT_CHALLENGE_STATUSES,
  readChallengeFilters,
  readHabitFilters,
  readHistoryFilters,
  readTeamHabitFilters,
  writeHabitFilters,
  writeHistoryFilters,
  writeChallengeFilters,
  writeTeamHabitFilters,
  type ChallengeFilters,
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

describe('challenge list filters (specs/005 FR-025)', () => {
  it('defaults to active and upcoming, page 1, with an empty URL', () => {
    const filters = readChallengeFilters(params(''));
    expect(filters).toEqual({ status: [...DEFAULT_CHALLENGE_STATUSES], activityType: '', from: '', to: '', page: 1 });
    expect(DEFAULT_CHALLENGE_STATUSES).toEqual(['active', 'upcoming']);
    expect(writeChallengeFilters(filters).toString()).toBe('');
  });

  it('reads every filter and repeats status in the canonical order', () => {
    const filters = readChallengeFilters(params('status=ended&status=upcoming&type=sleep&from=2026-12-01&to=2026-12-31&page=3'));
    expect(filters).toEqual({ status: ['upcoming', 'ended'], activityType: 'sleep', from: '2026-12-01', to: '2026-12-31', page: 3 });
    expect(writeChallengeFilters(filters).toString()).toBe('status=upcoming&status=ended&type=sleep&from=2026-12-01&to=2026-12-31&page=3');
  });

  it('drops unknown values', () => {
    const filters = readChallengeFilters(params('status=finished&type=yoga&from=2026-02-30&to=soon&page=0'));
    expect(filters).toEqual({ status: [...DEFAULT_CHALLENGE_STATUSES], activityType: '', from: '', to: '', page: 1 });
  });

  it('keeps the known statuses next to an unknown one', () => {
    expect(readChallengeFilters(params('status=ended&status=nope')).status).toEqual(['ended']);
  });

  it('treats the default set in any order as the default and leaves it out of the URL', () => {
    const filters = readChallengeFilters(params('status=upcoming&status=active'));
    expect(filters.status).toEqual([...DEFAULT_CHALLENGE_STATUSES]);
    expect(writeChallengeFilters({ ...filters, status: ['upcoming', 'active'] }).toString()).toBe('');
  });

  it('round-trips every combination of statuses, types and dates', () => {
    const subsets = Array.from({ length: 1 << CHALLENGE_STATUSES.length }, (_, mask) =>
      CHALLENGE_STATUSES.filter((_, i) => mask & (1 << i)),
    ).filter((subset) => subset.length > 0);
    for (const status of subsets) {
      for (const activityType of ['', ...ACTIVITY_TYPES] as const) {
        for (const [from, to] of [['', ''], ['2026-12-01', ''], ['', '2026-12-31'], ['2026-12-01', '2026-12-31']]) {
          for (const page of [1, 2]) {
            const filters: ChallengeFilters = { status: [...status], activityType, from: from!, to: to!, page };
            const back = readChallengeFilters(writeChallengeFilters(filters));
            expect(new Set(back.status)).toEqual(new Set(status));
            expect(back).toEqual({ ...filters, status: back.status });
          }
        }
      }
    }
  });
});
