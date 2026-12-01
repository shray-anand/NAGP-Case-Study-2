// SC-002: whatever order changes arrive in, and however often each is delivered, the final streak
// equals the rules applied to the final entries (tasks T041, FR-014). Seeded, so a failure
// reproduces: set STREAK_PROPERTY_SEED to rerun one.
import assert from 'node:assert/strict';
import { after, before, describe, it } from 'node:test';
import { computeStreak, isNewerChange, type DayEntry } from '../src/streak-rules.ts';
import { Processor, activityLogged, createStreakTable, newMember, startDynamo, values, type Dynamo } from './harness.ts';

const ORDERINGS = 100;
const SEED = Number(process.env.STREAK_PROPERTY_SEED ?? 20261130);

/** mulberry32: a small seeded PRNG. */
function prng(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

let dynamo: Dynamo;
let processor: Processor;

before(async () => {
  dynamo = await startDynamo();
  processor = new Processor(dynamo, await createStreakTable(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('SC-002: shuffled orderings with repeats', () => {
  it(`${ORDERINGS} random histories, each delivered shuffled with repeats, end at the rules' result`, async () => {
    const random = prng(SEED);
    const pick = <T>(items: readonly T[]): T => items[Math.floor(random() * items.length)] as T;

    for (let run = 0; run < ORDERINGS; run++) {
      const member = newMember();
      // A history: up to 14 changes over a 30-day span, some days changed more than once.
      const changes = Array.from({ length: 3 + Math.floor(random() * 12) }, (_, i) => {
        const day = 1 + Math.floor(random() * 30);
        return {
          date: `2026-11-${String(day).padStart(2, '0')}`,
          status: pick(['done', 'missed'] as const),
          occurredAt: new Date(Date.UTC(2026, 11, 1, 0, 0, i)).toISOString(),
        };
      });
      const events = changes.map((c) => activityLogged(member, c));

      // The final status per day, by the replacement rule.
      const final = new Map<string, { status: 'done' | 'missed'; occurredAt: string; eventId: string }>();
      for (const [i, change] of changes.entries()) {
        const eventId = (events[i]!.detail as { eventId: string }).eventId;
        const stored = final.get(change.date);
        if (!stored || isNewerChange({ occurredAt: change.occurredAt, eventId }, { changedAt: stored.occurredAt, eventId: stored.eventId })) {
          final.set(change.date, { status: change.status, occurredAt: change.occurredAt, eventId });
        }
      }
      const expected = computeStreak([...final.entries()].map(([date, v]): DayEntry => ({ date, status: v.status })));

      // Shuffle, then add repeats.
      const delivery = [...events];
      for (let i = delivery.length - 1; i > 0; i--) {
        const j = Math.floor(random() * (i + 1));
        [delivery[i], delivery[j]] = [delivery[j]!, delivery[i]!];
      }
      const repeats = Math.floor(random() * 4);
      for (let r = 0; r < repeats; r++) {
        delivery.splice(Math.floor(random() * (delivery.length + 1)), 0, pick(events));
      }

      for (const event of delivery) {
        await processor.handler(event);
      }

      const streak = await processor.streak(member);
      assert.deepEqual(
        values(streak),
        { currentStreak: expected.currentStreak, longestStreak: expected.longestStreak },
        `seed ${SEED}, run ${run}`,
      );
      assert.equal(streak?.latestDoneDate ?? null, expected.latestDoneDate, `seed ${SEED}, run ${run}`);
    }
  });
});
