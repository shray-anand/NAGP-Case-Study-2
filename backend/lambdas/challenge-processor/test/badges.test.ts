// The badge rules against the shared cases (tasks T066; data-model.md section 11, research R8).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import catalog from '../../../services/challenge/badge-rules/badges.json' with { type: 'json' };
import cases from '../../../services/challenge/badge-rules/cases.json' with { type: 'json' };
import { BADGES, KNOWN_RULE_KINDS, newAwards, type BadgeTrigger } from '../src/badges.ts';

type Step = BadgeTrigger & { expectedAwards: string[] };

describe('badge cases', () => {
  for (const c of cases.cases as Array<{ name: string; steps: Step[] }>) {
    it(c.name, () => {
      const held = new Set<string>();
      c.steps.forEach((step, index) => {
        const { expectedAwards, ...trigger } = step;
        const awarded = newAwards(trigger as BadgeTrigger, held);
        assert.deepEqual(awarded, expectedAwards, `step ${index + 1}`);
        for (const id of awarded) {
          held.add(id);
        }
      });
    });
  }
});

describe('the catalog', () => {
  it('loads every badge in file order', () => {
    assert.deepEqual(
      BADGES.map((b) => b.id),
      catalog.badges.map((b) => b.id),
    );
  });

  it('has only rule kinds the processor evaluates', () => {
    for (const badge of catalog.badges) {
      assert.ok(KNOWN_RULE_KINDS.includes(badge.rule.kind as never), `${badge.id}: ${badge.rule.kind}`);
    }
  });

  it('has the five badges of data-model.md section 11, as unique slugs', () => {
    const ids = catalog.badges.map((b) => b.id);
    assert.deepEqual(ids, ['first-step', 'one-week-strong', 'thirty-day-habit', 'goal-achieved', 'challenge-finisher']);
    assert.equal(new Set(ids).size, ids.length);
    for (const id of ids) {
      assert.match(id, /^[a-z0-9-]{1,40}$/);
    }
  });
});
