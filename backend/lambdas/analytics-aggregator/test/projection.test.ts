// The aggregator's pure rules against analytics-rules/cases.json (task T008; data-model.md sections
// 1, 2, 3, 5 and 7, research R4, R10 and R15).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import cases from '../../../services/insight/analytics-rules/cases.json' with { type: 'json' };
import {
  addDays,
  dateExpiresAt,
  deltas,
  isNewer,
  pruneRuns,
  setDay,
  writeExpiresAt,
  type DayStatusValue,
} from '../src/projection.ts';

interface MemberCase {
  name: string;
  habits: Array<{ habitId: string; activityType: string }>;
  changes: Array<{ habitId: string; date: string; status: string }>;
  completions?: Array<{ habitId: string; date: string }>;
  expected: {
    runs: Record<string, string[]>;
    days: Array<{ date: string; activityType: string; done: number; missed: number; completed?: number }>;
  };
}

/** Applies a case the way the aggregator does: runs by setDay, member days by summed deltas. */
function project(memberCase: MemberCase) {
  const typeOf = new Map(memberCase.habits.map((h) => [h.habitId, h.activityType]));
  const runs = new Map<string, string[]>(memberCase.habits.map((h) => [h.habitId, []]));
  const statuses = new Map<string, DayStatusValue>();
  const days = new Map<string, { date: string; activityType: string; done: number; missed: number; completed: number }>();
  const dayOf = (date: string, activityType: string) => {
    const key = `${date}#${activityType}`;
    let entry = days.get(key);
    if (!entry) {
      entry = { date, activityType, done: 0, missed: 0, completed: 0 };
      days.set(key, entry);
    }
    return entry;
  };
  for (const change of memberCase.changes) {
    const status = change.status as DayStatusValue;
    const key = `${change.habitId}#${change.date}`;
    const delta = deltas(statuses.get(key), status);
    statuses.set(key, status);
    runs.set(change.habitId, setDay(runs.get(change.habitId) ?? [], change.date, status === 'done'));
    const entry = dayOf(change.date, typeOf.get(change.habitId) ?? '');
    entry.done += delta.done;
    entry.missed += delta.missed;
    assert.ok(entry.done >= 0 && entry.missed >= 0, 'member day counts are never negative');
  }
  for (const completion of memberCase.completions ?? []) {
    dayOf(completion.date, typeOf.get(completion.habitId) ?? '').completed += 1;
  }
  const nonZero = [...days.values()]
    .filter((d) => d.done !== 0 || d.missed !== 0 || d.completed !== 0)
    .sort((a, b) => `${a.date}#${a.activityType}`.localeCompare(`${b.date}#${b.activityType}`));
  return { runs: Object.fromEntries(runs), days: nonZero };
}

describe('member cases (analytics-rules/cases.json)', () => {
  for (const memberCase of cases.members as MemberCase[]) {
    it(memberCase.name, () => {
      const actual = project(memberCase);
      assert.deepEqual(actual.runs, memberCase.expected.runs);
      const expectedDays = memberCase.expected.days
        .map((d) => ({ ...d, completed: d.completed ?? 0 }))
        .sort((a, b) => `${a.date}#${a.activityType}`.localeCompare(`${b.date}#${b.activityType}`));
      assert.deepEqual(actual.days, expectedDays);
    });
  }
});

describe('setDay', () => {
  it('README example: a backfill joins two runs, and missing it again splits them', () => {
    const joined = setDay(['2026-03-08/2026-03-09', '2026-03-11/2026-03-12'], '2026-03-10', true);
    assert.deepEqual(joined, ['2026-03-08/2026-03-12']);
    assert.deepEqual(setDay(joined, '2026-03-10', false), ['2026-03-08/2026-03-09', '2026-03-11/2026-03-12']);
  });

  it('a day already done, or a day in no run set to not done, changes nothing', () => {
    assert.deepEqual(setDay(['2026-03-08/2026-03-10'], '2026-03-09', true), ['2026-03-08/2026-03-10']);
    assert.deepEqual(setDay(['2026-03-08/2026-03-10'], '2026-03-12', false), ['2026-03-08/2026-03-10']);
  });

  it('shrinks a run from either end and removes a one-day run', () => {
    assert.deepEqual(setDay(['2026-03-08/2026-03-10'], '2026-03-08', false), ['2026-03-09/2026-03-10']);
    assert.deepEqual(setDay(['2026-03-08/2026-03-10'], '2026-03-10', false), ['2026-03-08/2026-03-09']);
    assert.deepEqual(setDay(['2026-03-08/2026-03-08'], '2026-03-08', false), []);
  });

  it('keeps runs sorted and non-adjacent across a month end', () => {
    assert.deepEqual(setDay(['2026-03-01/2026-03-01'], '2026-02-28', true), ['2026-02-28/2026-03-01']);
    assert.deepEqual(setDay(['2026-03-05/2026-03-05'], '2026-03-01', true), ['2026-03-01/2026-03-01', '2026-03-05/2026-03-05']);
  });
});

describe('deltas (data-model.md section 7)', () => {
  const cases: Array<[DayStatusValue | undefined, DayStatusValue, number, number]> = [
    [undefined, 'done', 1, 0],
    [undefined, 'missed', 0, 1],
    ['done', 'done', 0, 0],
    ['done', 'missed', -1, 1],
    ['missed', 'done', 1, -1],
    ['missed', 'missed', 0, 0],
  ];
  for (const [old, next, done, missed] of cases) {
    it(`${old ?? 'none'} → ${next}: done ${done}, missed ${missed}`, () => {
      assert.deepEqual(deltas(old, next), { done, missed });
    });
  }
});

describe('pruning and expiry (research R10)', () => {
  it('drops intervals ending more than 400 days before the write, and keeps one ending exactly 400 days before', () => {
    const today = '2027-04-15';
    const edge = addDays(today, -400);
    const older = addDays(today, -401);
    const runs = [`${addDays(older, -3)}/${older}`, `${addDays(edge, -1)}/${edge}`, `${today}/${today}`];
    assert.deepEqual(pruneRuns(runs, today), runs.slice(1));
  });

  it('HabitRuns.expiresAt is the write time + 400 days; dated items expire 400 days after their date at 00:00 UTC', () => {
    const now = new Date('2026-03-10T15:30:00.000Z');
    assert.equal(writeExpiresAt(now), Date.UTC(2026, 2, 10, 15, 30) / 1000 + 400 * 86400);
    assert.equal(dateExpiresAt('2026-03-10'), Date.UTC(2027, 3, 14) / 1000);
    assert.equal(dateExpiresAt('2026-03-10'), Date.UTC(2026, 2, 10) / 1000 + 400 * 86400);
  });
});

describe('the newer-than rule (data-model.md section 2)', () => {
  const stored = { changedAt: '2026-03-10T10:00:00.000100Z', eventId: 'b' };
  it('a later occurredAt is newer, to the microsecond', () => {
    assert.equal(isNewer({ occurredAt: '2026-03-10T10:00:00.000101Z', eventId: 'a' }, stored), true);
    assert.equal(isNewer({ occurredAt: '2026-03-10T10:00:00.000099Z', eventId: 'z' }, stored), false);
  });
  it('the same occurredAt is broken by the greater eventId, by ordinal', () => {
    assert.equal(isNewer({ occurredAt: stored.changedAt, eventId: 'c' }, stored), true);
    assert.equal(isNewer({ occurredAt: stored.changedAt, eventId: 'B' }, stored), false);
    assert.equal(isNewer({ occurredAt: stored.changedAt, eventId: 'b' }, stored), false);
  });
});
