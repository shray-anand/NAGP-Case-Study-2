// The processor half of the streak rules against the shared cases (tasks T018, FR-015).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import cases from '../../../services/tracking/streak-rules/cases.json' with { type: 'json' };
import { computeStreak, isNewerChange, type DayEntry } from '../src/streak-rules.ts';

interface StreakCase {
  name: string;
  entries: DayEntry[];
  today: string;
  expected: {
    processor: { currentStreak: number; longestStreak: number; latestDoneDate: string | null };
  };
}

describe('computeStreak against backend/services/tracking/streak-rules/cases.json', () => {
  for (const c of cases as StreakCase[]) {
    it(c.name, () => {
      assert.deepEqual(computeStreak(c.entries), c.expected.processor);
    });
  }

  it('gives the same result whatever order the entries come in', () => {
    for (const c of cases as StreakCase[]) {
      const reversed = [...c.entries].reverse();
      assert.deepEqual(computeStreak(reversed), c.expected.processor, c.name);
    }
  });
});

describe('isNewerChange', () => {
  const stored = { changedAt: '2026-11-30T10:00:00.000Z', eventId: '5' };

  it('a later occurredAt wins', () => {
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00.001Z', eventId: '0' }, stored), true);
  });

  it('an earlier occurredAt is stale', () => {
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T09:59:59.999Z', eventId: '9' }, stored), false);
  });

  it('an equal occurredAt falls back to the greater eventId', () => {
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00Z', eventId: '6' }, stored), true);
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00Z', eventId: '4' }, stored), false);
  });

  it('compares to the microsecond, as Tracking stamps occurredAt, before falling back to eventId', () => {
    const earlier = { changedAt: '2026-11-30T10:00:00.123400+00:00', eventId: '9' };
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00.123900+00:00', eventId: '0' }, earlier), true);
    const later = { changedAt: '2026-11-30T10:00:00.123900+00:00', eventId: '0' };
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00.123400+00:00', eventId: '9' }, later), false);
    // Seven fraction digits (.NET's round-trip format): the 7th is ignored, so this is a tie.
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00.1234005Z', eventId: 'a' }, earlier), true);
    // Three digits and six digits name the same instant.
    assert.equal(isNewerChange({ occurredAt: '2026-11-30T10:00:00.123Z', eventId: '0' }, { changedAt: '2026-11-30T10:00:00.123000Z', eventId: '1' }), false);
  });

  it('the same change is not newer than itself', () => {
    assert.equal(isNewerChange({ occurredAt: stored.changedAt, eventId: stored.eventId }, stored), false);
  });
});
