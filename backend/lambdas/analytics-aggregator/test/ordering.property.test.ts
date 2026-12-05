// SC-003, FR-016: any delivery order, with repeats, gives the figures of the final statuses (task
// T042; data-model.md sections 1, 3, 5 and 7, research R4 and R15). Random members on two teams,
// random habits of random types, day histories with corrections (some changes share an occurredAt
// and are told apart by eventId), streak updates (some before any log of their habit) and completed
// habits, from a seeded generator. Each scenario is delivered in several shuffled orders, with
// random repeats, in small concurrent batches, with fresh IDs each time, against DynamoDB Local.
// The final items must equal what projection.ts computes from the final statuses. Rerun one
// scenario with ANALYTICS_PROPERTY_SEED=<seed>.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import { QueryCommand } from '@aws-sdk/lib-dynamodb';
import {
  Aggregator,
  activityLogged,
  createTables,
  day,
  habitCompleted,
  startDynamo,
  streakUpdated,
  type Dynamo,
  type Member,
} from './harness.ts';
import { isNewer, setDay, utcDate, type DayStatusValue } from '../src/projection.ts';

const SCENARIOS = 10;
const ORDERINGS_PER_SCENARIO = 10;
const BATCH = 3;
const ACTIVITY_TYPES = ['exercise', 'hydration', 'sleep'] as const;

/** mulberry32: a small seeded generator, so a failing seed can be rerun. */
function generator(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

interface Scenario {
  members: Array<{ team: number; habits: Array<{ type: string }> }>;
  logs: Array<{ member: number; habit: number; date: number; status: DayStatusValue; at: number }>;
  streaks: Array<{ member: number; habit: number; longest: number; at: number }>;
  completions: Array<{ member: number; habit: number }>;
}

function scenario(random: () => number): Scenario {
  const int = (min: number, max: number) => min + Math.floor(random() * (max - min + 1));
  const pick = <T>(items: readonly T[]): T => items[Math.floor(random() * items.length)] as T;
  const members = Array.from({ length: int(3, 4) }, () => ({
    team: int(0, 1),
    habits: Array.from({ length: int(1, 2) }, () => ({ type: pick(ACTIVITY_TYPES) })),
  }));
  const logs: Scenario['logs'] = [];
  const streaks: Scenario['streaks'] = [];
  const completions: Scenario['completions'] = [];
  members.forEach((member, m) => {
    member.habits.forEach((_, h) => {
      for (let date = -6; date <= 0; date++) {
        if (random() < 0.4) {
          continue;
        }
        // 1 to 3 changes of the day; `at` repeats sometimes, so eventId breaks the tie.
        for (let change = int(1, 3); change > 0; change--) {
          logs.push({ member: m, habit: h, date, status: random() < 0.7 ? 'done' : 'missed', at: int(0, 40) });
        }
      }
      for (let n = int(0, 2); n > 0; n--) {
        streaks.push({ member: m, habit: h, longest: int(0, 9), at: int(0, 40) });
      }
      if (random() < 0.3) {
        completions.push({ member: m, habit: h });
      }
    });
  });
  return { members, logs, streaks, completions };
}

interface Built {
  members: Array<Member & { habits: Array<{ habitId: string; type: string }> }>;
  teams: string[];
  events: Array<Record<string, unknown>>;
  expected: Expected;
}

interface Expected {
  user: Map<string, { runs: Map<string, { runs: string[]; longestStreak?: number }>; days: Map<string, [number, number, number]> }>;
  team: Map<string, Map<string, { done: number; missed: number; contributors: string[] }>>;
}

const BASE = Date.now() - 2 * 60 * 60 * 1000;
const at = (n: number): string => new Date(BASE + n * 1000).toISOString();

/** Builds one ordering's events with fresh IDs, and the figures of its final statuses. */
function build(s: Scenario): Built {
  const teams = [randomUUID(), randomUUID()];
  const members = s.members.map((m) => ({
    userId: randomUUID(),
    teamId: teams[m.team] as string,
    habitId: '',
    habits: m.habits.map((h) => ({ habitId: randomUUID(), type: h.type })),
  }));
  const events: Array<Record<string, unknown>> = [];
  const finals = new Map<string, { status: DayStatusValue; occurredAt: string; eventId: string; member: number; habit: number; date: string }>();
  for (const log of s.logs) {
    const member = members[log.member]!;
    const habit = member.habits[log.habit]!;
    const eventId = randomUUID();
    const date = day(log.date);
    events.push(activityLogged(member, { habitId: habit.habitId, activityType: habit.type, date, status: log.status, eventId, occurredAt: at(log.at) }));
    const key = `${log.member}#${log.habit}#${date}`;
    const stored = finals.get(key);
    if (!stored || isNewer({ occurredAt: at(log.at), eventId }, { changedAt: stored.occurredAt, eventId: stored.eventId })) {
      finals.set(key, { status: log.status, occurredAt: at(log.at), eventId, member: log.member, habit: log.habit, date });
    }
  }
  const streaks = new Map<string, { longest: number; occurredAt: string; eventId: string }>();
  for (const streak of s.streaks) {
    const member = members[streak.member]!;
    const habit = member.habits[streak.habit]!;
    const eventId = randomUUID();
    events.push(streakUpdated(member, streak.longest, { habitId: habit.habitId, eventId, occurredAt: at(streak.at) }));
    const stored = streaks.get(habit.habitId);
    if (!stored || isNewer({ occurredAt: at(streak.at), eventId }, { changedAt: stored.occurredAt, eventId: stored.eventId })) {
      streaks.set(habit.habitId, { longest: streak.longest, occurredAt: at(streak.at), eventId });
    }
  }
  const completedOn = new Map<string, string>();
  for (const completion of s.completions) {
    const member = members[completion.member]!;
    const habit = member.habits[completion.habit]!;
    const event = habitCompleted(member, { habitId: habit.habitId, activityType: habit.type });
    events.push(event);
    completedOn.set(habit.habitId, utcDate((event.detail as { occurredAt: string }).occurredAt));
  }

  const expected: Expected = { user: new Map(), team: new Map(teams.map((t) => [t, new Map()])) };
  const userOf = (userId: string) => {
    let entry = expected.user.get(userId);
    if (!entry) {
      entry = { runs: new Map(), days: new Map() };
      expected.user.set(userId, entry);
    }
    return entry;
  };
  const dayOf = (userId: string, key: string): [number, number, number] => {
    const days = userOf(userId).days;
    let figures = days.get(key);
    if (!figures) {
      figures = [0, 0, 0];
      days.set(key, figures);
    }
    return figures;
  };
  members.forEach((member) => {
    for (const habit of member.habits) {
      const final = [...finals.values()].filter((f) => members[f.member] === member && member.habits[f.habit] === habit);
      const touched = final.length > 0 || streaks.has(habit.habitId) || completedOn.has(habit.habitId);
      if (!touched) {
        continue;
      }
      const runs = final.filter((f) => f.status === 'done').reduce<string[]>((r, f) => setDay(r, f.date, true), []);
      userOf(member.userId).runs.set(habit.habitId, { runs, longestStreak: streaks.get(habit.habitId)?.longest });
      for (const f of final) {
        const figures = dayOf(member.userId, `${f.date}#${habit.type}`);
        figures[f.status === 'done' ? 0 : 1] += 1;
        const buckets = expected.team.get(member.teamId)!;
        const bucketKey = `${f.date}#${habit.type}`;
        const bucket = buckets.get(bucketKey) ?? { done: 0, missed: 0, contributors: [] };
        bucket[f.status] += 1;
        if (!bucket.contributors.includes(member.userId)) {
          bucket.contributors = [...bucket.contributors, member.userId].sort();
        }
        buckets.set(bucketKey, bucket);
      }
      const completed = completedOn.get(habit.habitId);
      if (completed !== undefined) {
        dayOf(member.userId, `${completed}#${habit.type}`)[2] += 1;
      }
    }
  });
  return { members, teams, events, expected };
}

async function query(dynamo: Dynamo, table: string, pk: string): Promise<Array<Record<string, unknown>>> {
  const items: Array<Record<string, unknown>> = [];
  let startKey: Record<string, unknown> | undefined;
  do {
    const page = await dynamo.db.send(
      new QueryCommand({ TableName: table, KeyConditionExpression: 'pk = :pk', ExpressionAttributeValues: { ':pk': pk }, ConsistentRead: true, ExclusiveStartKey: startKey }),
    );
    items.push(...(page.Items ?? []));
    startKey = page.LastEvaluatedKey;
  } while (startKey);
  return items;
}

/** The figures actually stored, in the shape of `Expected`. */
async function actual(dynamo: Dynamo, aggregator: Aggregator, built: Built): Promise<Expected> {
  const result: Expected = { user: new Map(), team: new Map() };
  for (const member of built.members) {
    const runs = new Map<string, { runs: string[]; longestStreak?: number }>();
    const days = new Map<string, [number, number, number]>();
    for (const item of await query(dynamo, aggregator.tables.user, `USER#${member.userId}`)) {
      const sk = String(item.sk);
      if (sk.startsWith('RUNS#')) {
        runs.set(String(item.habitId), { runs: item.runs as string[], longestStreak: item.longestStreak as number | undefined });
      } else if (sk.startsWith('DAY#')) {
        const figures: [number, number, number] = [Number(item.done ?? 0), Number(item.missed ?? 0), Number(item.completed ?? 0)];
        if (figures.some((n) => n !== 0)) {
          days.set(sk.slice('DAY#'.length), figures);
        }
      }
    }
    if (runs.size > 0 || days.size > 0) {
      result.user.set(member.userId, { runs, days });
    }
  }
  for (const teamId of built.teams) {
    const buckets = new Map<string, { done: number; missed: number; contributors: string[] }>();
    for (const item of await query(dynamo, aggregator.tables.team, `TEAM#${teamId}`)) {
      buckets.set(String(item.sk).slice('DAY#'.length), {
        done: Number(item.done ?? 0),
        missed: Number(item.missed ?? 0),
        contributors: [...((item.contributors as Set<string> | undefined) ?? [])].sort(),
      });
    }
    result.team.set(teamId, buckets);
  }
  return result;
}

/** Maps to sorted plain objects, so deepEqual compares content and not insertion order. */
function plain(value: unknown): unknown {
  if (value instanceof Map) {
    return Object.fromEntries([...value.entries()].sort(([a], [b]) => String(a).localeCompare(String(b))).map(([k, v]) => [k, plain(v)]));
  }
  if (Array.isArray(value)) {
    return value.map(plain);
  }
  if (value && typeof value === 'object') {
    return Object.fromEntries(Object.entries(value).filter(([, v]) => v !== undefined).map(([k, v]) => [k, plain(v)]));
  }
  return value;
}

let dynamo: Dynamo;
let aggregator: Aggregator;

before(async () => {
  dynamo = await startDynamo();
  aggregator = new Aggregator(dynamo, await createTables(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('SC-003: delivery order and repeats never change the figures', () => {
  const fixed = process.env.ANALYTICS_PROPERTY_SEED;
  const seeds = fixed !== undefined ? [Number(fixed)] : Array.from({ length: SCENARIOS }, () => Math.floor(Math.random() * 2 ** 31));
  for (const seed of seeds) {
    it(`seed ${seed}: ${ORDERINGS_PER_SCENARIO} shuffled orderings with repeats`, async () => {
      const random = generator(seed);
      const s = scenario(random);
      for (let ordering = 1; ordering <= ORDERINGS_PER_SCENARIO; ordering++) {
        const where = `ANALYTICS_PROPERTY_SEED=${seed}, ordering ${ordering}`;
        const built = build(s);
        // Shuffle, then repeat about a fifth of the events at random places.
        const deliveries = [...built.events];
        for (const event of built.events) {
          if (random() < 0.2) {
            deliveries.push(event);
          }
        }
        for (let i = deliveries.length - 1; i > 0; i--) {
          const j = Math.floor(random() * (i + 1));
          [deliveries[i], deliveries[j]] = [deliveries[j]!, deliveries[i]!];
        }
        try {
          for (let i = 0; i < deliveries.length; i += BATCH) {
            await Promise.all(deliveries.slice(i, i + BATCH).map((event) => aggregator.deliver(event)));
          }
          assert.deepEqual(plain(await actual(dynamo, aggregator, built)), plain(built.expected));
        } catch (error) {
          console.error(`Failed with ${where}`);
          throw error;
        }
      }
    });
  }
});
