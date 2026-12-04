// SC-003: any delivery order, with repeats, gives the same progress, standings and badges (tasks
// T047, T068; research R6, R7). Random members on two teams, joins before, on and after logged days,
// day histories with corrections, streak updates and completed habits, from a seeded generator.
// Each scenario is delivered in several shuffled orders with random repeats, with fresh IDs each
// time, against DynamoDB Local. The final state must equal what scoring.ts computes from the final
// statuses. Rerun one scenario with CHALLENGE_PROPERTY_SEED=<seed>.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import {
  Processor,
  activityLogged,
  challengeJoined,
  counted,
  createProgressTable,
  day,
  figures,
  habitCompleted,
  startDynamo,
  streakUpdated,
  type Challenge,
  type Dynamo,
  type Member,
} from './harness.ts';
import { countedDates, inWindow, teamStanding, type DayRecord } from '../src/scoring.ts';

const SCENARIOS = 10;
const ORDERINGS_PER_SCENARIO = 10;
const ACTIVITY_TYPES = ['exercise', 'hydration'] as const;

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
  challenges: Array<{ type: string; start: number; end: number; target: number }>;
  joins: Array<{ member: number; challenge: number; joinedOn: number }>;
  logs: Array<{ member: number; habit: number; date: number; status: 'done' | 'missed'; at: number; tie: string }>;
  streaks: Array<{ member: number; longest: number }>;
  completions: Array<{ member: number }>;
}

function scenario(random: () => number): Scenario {
  const int = (min: number, max: number) => min + Math.floor(random() * (max - min + 1));
  const pick = <T>(items: readonly T[]): T => items[Math.floor(random() * items.length)] as T;
  const members = Array.from({ length: int(3, 4) }, () => ({
    team: int(0, 1),
    habits: Array.from({ length: int(1, 2) }, () => ({ type: pick(ACTIVITY_TYPES) })),
  }));
  const challenges = Array.from({ length: 2 }, () => {
    const start = int(-6, -2);
    const end = int(-1, 2);
    return { type: pick(ACTIVITY_TYPES), start, end, target: int(1, Math.min(3, end - start + 1)) };
  });
  const joins: Scenario['joins'] = [];
  members.forEach((_, member) =>
    challenges.forEach((c, challenge) => {
      if (random() < 0.75) {
        joins.push({ member, challenge, joinedOn: int(c.start - 2, Math.min(c.end, 0)) });
      }
    }),
  );
  const logs: Scenario['logs'] = [];
  let at = 0;
  members.forEach((m, member) => {
    for (let i = int(2, 4); i > 0; i--) {
      // Few dates, so corrections of one habit and day happen often.
      logs.push({
        member,
        habit: int(0, m.habits.length - 1),
        date: int(-6, 0),
        status: random() < 0.65 ? 'done' : 'missed',
        // Mostly distinct times; sometimes a tie, settled by the eventId.
        at: random() < 0.1 ? at : ++at,
        tie: randomHex(random),
      });
    }
  });
  const streaks = members.flatMap((_, member) => (random() < 0.5 ? [{ member, longest: int(0, 35) }] : []));
  const completions = members.flatMap((_, member) => (random() < 0.3 ? [{ member }] : []));
  return { members, challenges, joins, logs, streaks, completions };
}

function randomHex(random: () => number): string {
  return Array.from({ length: 8 }, () => Math.floor(random() * 16).toString(16)).join('');
}

/** One run of a scenario with fresh IDs: its members, challenges and events. */
function materialise(s: Scenario) {
  const teams = [randomUUID(), randomUUID()];
  const members = s.members.map((m) => {
    const habits = m.habits.map((h) => ({ id: randomUUID(), type: h.type }));
    const member: Member = { userId: randomUUID(), teamId: teams[m.team] as string, habitId: habits[0]!.id };
    return { member, habits };
  });
  const challenges: Challenge[] = s.challenges.map((c) => ({
    challengeId: randomUUID(),
    activityType: c.type,
    startDate: day(c.start),
    endDate: day(c.end),
    target: c.target,
  }));
  const base = Date.now() - 3600_000;
  const events: Array<Record<string, unknown>> = [];
  for (const j of s.joins) {
    events.push(challengeJoined(members[j.member]!.member, challenges[j.challenge]!, day(j.joinedOn)));
  }
  for (const l of s.logs) {
    const { member, habits } = members[l.member]!;
    const habit = habits[l.habit]!;
    // eventIds share a prefix so a tie in occurredAt is decided by the scenario's tie-breaker.
    const eventId = `${l.tie}-0000-4000-8000-${randomUUID().slice(-12)}`;
    events.push(
      activityLogged(member, {
        date: day(l.date),
        status: l.status,
        habitId: habit.id,
        activityType: habit.type,
        occurredAt: new Date(base + l.at * 1000).toISOString(),
        eventId,
      }),
    );
  }
  for (const st of s.streaks) {
    events.push(streakUpdated(members[st.member]!.member, st.longest));
  }
  for (const c of s.completions) {
    events.push(habitCompleted(members[c.member]!.member));
  }
  return { members, challenges, events };
}

/** What every final value must be, from the final statuses and the event history. */
function expected(s: Scenario, run: ReturnType<typeof materialise>) {
  const finalStatus = new Map<string, { at: number; eventId: string; record: DayRecord }>();
  const everDone = new Map<number, DayRecord[]>();
  run.events.forEach((event) => {
    if (event['detail-type'] !== 'ActivityLogged') {
      return;
    }
    const detail = event.detail as { occurredAt: string; eventId: string; data: { userId: string; habitId: string; activityType: string; activityDate: string; status: 'done' | 'missed' } };
    const member = run.members.findIndex((m) => m.member.userId === detail.data.userId);
    const record: DayRecord = { date: detail.data.activityDate, habitId: detail.data.habitId, activityType: detail.data.activityType, status: detail.data.status };
    const key = `${detail.data.habitId}|${record.date}`;
    const at = Date.parse(detail.occurredAt);
    const current = finalStatus.get(key);
    if (!current || at > current.at || (at === current.at && detail.eventId > current.eventId)) {
      finalStatus.set(key, { at, eventId: detail.eventId, record: { ...record, habitId: `${member}|${record.habitId}` } });
    }
    if (record.status === 'done') {
      everDone.set(member, [...(everDone.get(member) ?? []), record]);
    }
  });
  const daysOf = (member: number) =>
    [...finalStatus.values()].map((v) => v.record).filter((r) => r.habitId.startsWith(`${member}|`));

  const progress = s.joins.map((j) => {
    const c = run.challenges[j.challenge]!;
    const enrollment = { joinedOn: day(j.joinedOn), startDate: c.startDate, endDate: c.endDate, target: c.target, activityType: c.activityType };
    const dates = countedDates(enrollment, daysOf(j.member));
    const possible = new Set(
      (everDone.get(j.member) ?? []).filter((r) => r.activityType === c.activityType && inWindow(r.date, enrollment)).map((r) => r.date),
    );
    return { ...j, dates, mayReach: possible.size >= c.target, reaches: dates.length >= c.target };
  });

  const standings = new Map<string, ReturnType<typeof teamStanding>>();
  run.challenges.forEach((c, ci) => {
    for (const team of [0, 1]) {
      const counts = progress.filter((p) => p.challenge === ci && s.members[p.member]!.team === team).map((p) => p.dates.length);
      if (counts.length > 0) {
        standings.set(`${ci}|${team}`, teamStanding(c.target, counts));
      }
    }
  });

  const badges = s.members.map((_, member) => {
    const streak = Math.max(-1, ...s.streaks.filter((x) => x.member === member).map((x) => x.longest));
    const exact = new Set<string>();
    if ((everDone.get(member) ?? []).length > 0) exact.add('first-step');
    if (streak >= 7) exact.add('one-week-strong');
    if (streak >= 30) exact.add('thirty-day-habit');
    if (s.completions.some((c) => c.member === member)) exact.add('goal-achieved');
    const mine = progress.filter((p) => p.member === member);
    // challenge-finisher depends on the order when a correction removes a day after the target
    // was reached (never withdrawn, FR-023): it must be held when the final count reaches a
    // target, and can only be held when the days ever done could reach one.
    return { exact, finisherRequired: mine.some((p) => p.reaches), finisherPossible: mine.some((p) => p.mayReach) };
  });
  return { progress, standings, badges };
}

function shuffleWithRepeats<T>(items: readonly T[], random: () => number): T[] {
  const deliveries = [...items, ...items.filter(() => random() < 0.3)];
  for (let i = deliveries.length - 1; i > 0; i--) {
    const j = Math.floor(random() * (i + 1));
    [deliveries[i], deliveries[j]] = [deliveries[j] as T, deliveries[i] as T];
  }
  return deliveries;
}

let dynamo: Dynamo;
let processor: Processor;

before(async () => {
  dynamo = await startDynamo();
  processor = new Processor(dynamo, await createProgressTable(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('SC-003: delivery order and repeats change nothing', () => {
  const fixed = process.env.CHALLENGE_PROPERTY_SEED;
  const seeds = fixed !== undefined ? [Number(fixed)] : Array.from({ length: SCENARIOS }, () => Math.floor(Math.random() * 2 ** 31));
  const orderings = fixed !== undefined ? ORDERINGS_PER_SCENARIO * 4 : ORDERINGS_PER_SCENARIO;

  for (const seed of seeds) {
    it(`seed ${seed}: ${orderings} shuffled orderings with repeats`, async () => {
      const random = generator(seed);
      const s = scenario(random);
      // Every ordering's IDs and delivery order are drawn first, so a seed reruns exactly; the
      // orderings then run side by side, each one delivering its events one at a time.
      const runs = Array.from({ length: orderings }, () => {
        const run = materialise(s);
        return { run, deliveries: shuffleWithRepeats(run.events, random) };
      });
      await Promise.all(runs.map(async ({ run, deliveries }, ordering) => {
        const want = expected(s, run);
        const where = `CHALLENGE_PROPERTY_SEED=${seed}, ordering ${ordering}`;
        for (const event of deliveries) {
          await processor.deliver(event);
        }

        for (const p of want.progress) {
          const item = await processor.progress(run.members[p.member]!.member, run.challenges[p.challenge]!);
          assert.deepEqual(counted(item), p.dates, `${where}: member ${p.member} challenge ${p.challenge}`);
          assert.equal(item?.countedDays, p.dates.length, where);
        }
        for (const [ci, challenge] of run.challenges.entries()) {
          for (const team of [0, 1]) {
            const id = s.members.findIndex((m) => m.team === team);
            const actual = id < 0 ? undefined : figures(await processor.standing(challenge, run.members[id]!.member.teamId));
            const standing = want.standings.get(`${ci}|${team}`);
            assert.deepEqual(
              actual,
              standing && { participants: standing.participants, score: standing.score, cappedDays: standing.cappedDays, percentComplete: standing.percentComplete },
              `${where}: challenge ${ci} team ${team}`,
            );
          }
        }
        for (const [index, { member }] of run.members.entries()) {
          const held = new Set(await processor.badgeIds(member));
          const { exact, finisherRequired, finisherPossible } = want.badges[index]!;
          const others = new Set([...held].filter((b) => b !== 'challenge-finisher'));
          assert.deepEqual([...others].sort(), [...exact].sort(), `${where}: badges of member ${index}`);
          if (finisherRequired) assert.ok(held.has('challenge-finisher'), `${where}: member ${index} must hold challenge-finisher`);
          if (!finisherPossible) assert.ok(!held.has('challenge-finisher'), `${where}: member ${index} can't hold challenge-finisher`);
          assert.equal(processor.badgeAwards(member).length, held.size, `${where}: one BadgeAwarded per award`);
        }
      }));
    });
  }
});
