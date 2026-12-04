// The scoring rules against the shared cases (tasks T044; data-model.md section 10, research R7).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import cases from '../../../services/challenge/scoring-rules/cases.json' with { type: 'json' };
import {
  applyMemberChange,
  countedDates,
  emptyStanding,
  memberPercent,
  reachedTargetOn,
  teamStanding,
  type DayRecord,
  type Enrollment,
} from '../src/scoring.ts';

interface MemberCase {
  name: string;
  enrollment: Enrollment;
  days: DayRecord[];
  expected: { countedDates: string[]; countedDays: number; percentComplete: number };
}

interface TeamCase {
  name: string;
  target: number;
  members: number[];
  expected: { participants: number; score: number; cappedDays: number; percentComplete: number };
}

/** The final statuses: a later entry for the same habit and date replaces an earlier one. */
function finalStatuses(days: readonly DayRecord[]): DayRecord[] {
  const byKey = new Map<string, DayRecord>();
  for (const day of days) {
    byKey.set(`${day.habitId}|${day.date}`, day);
  }
  return [...byKey.values()];
}

describe('member cases', () => {
  for (const c of cases.members as MemberCase[]) {
    it(c.name, () => {
      const dates = countedDates(c.enrollment, finalStatuses(c.days));
      assert.deepEqual(dates, c.expected.countedDates);
      assert.equal(dates.length, c.expected.countedDays);
      assert.equal(memberPercent(dates.length, c.enrollment.target), c.expected.percentComplete);
    });
  }
});

describe('team cases', () => {
  for (const c of cases.teams as TeamCase[]) {
    it(`${c.name}: computed at once`, () => {
      const standing = teamStanding(c.target, c.members);
      assert.deepEqual(
        { participants: standing.participants, score: standing.score, cappedDays: standing.cappedDays, percentComplete: standing.percentComplete },
        c.expected,
      );
    });

    it(`${c.name}: built up one join and one change at a time`, () => {
      let standing = emptyStanding(c.target);
      for (const count of c.members) {
        standing = applyMemberChange(standing, 0, 0, true);
      }
      c.members.forEach((count) => {
        for (let n = 1; n <= count; n++) {
          standing = applyMemberChange(standing, n - 1, n, false);
        }
      });
      assert.deepEqual(
        { participants: standing.participants, score: standing.score, cappedDays: standing.cappedDays, percentComplete: standing.percentComplete },
        c.expected,
      );
    });
  }
});

describe('reachedTargetOn', () => {
  it('is the target-th counted day in date order, or undefined below the target', () => {
    assert.equal(reachedTargetOn(['2027-01-01', '2027-01-03', '2027-01-07'], 2), '2027-01-03');
    assert.equal(reachedTargetOn(['2027-01-01'], 2), undefined);
    assert.equal(reachedTargetOn(['2027-01-05'], 1), '2027-01-05');
  });
});

describe('a correction lowers a standing exactly', () => {
  it('removing a counted day undoes its score and capped day', () => {
    const joined = applyMemberChange(emptyStanding(2), 0, 0, true);
    const up = applyMemberChange(joined, 0, 3, false);
    const down = applyMemberChange(up, 3, 2, false);
    assert.deepEqual([up.score, up.cappedDays, up.percentComplete], [3, 2, 100]);
    assert.deepEqual([down.score, down.cappedDays, down.percentComplete], [2, 2, 100]);
    const back = applyMemberChange(down, 2, 1, false);
    assert.deepEqual([back.score, back.cappedDays, back.percentComplete], [1, 1, 50]);
  });
});
