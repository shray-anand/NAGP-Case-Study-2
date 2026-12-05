// Insights and the team view end to end (specs/006-insights-manager-view quickstart sections 2 to 6;
// tasks T028, T041, T046, T049, T050). A fresh team per run, "Smoke Insights <run>", so its buckets
// start empty: members 1 to 3 have an exercise habit, member 4 a sleep habit, and a fifth account
// becomes the team's manager. A second fresh team holds one member. Earlier days are seeded on the bus,
// because slice 4's logging window doesn't allow them on a new habit; today always goes through Tracking.
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual } from '../assert.ts';
import { deadLetters, seedActivityLogged, type SeedInput } from '../bus-seed.ts';
import { ensureTeam, waitUntil } from '../challenge-client.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, call, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import {
  ACTIVITY_TYPES,
  INSIGHTS_URL,
  checkMemberAnalytics,
  checkTeamAnalytics,
  getJson,
  insightApi,
  uuidsIn,
  type AnalyticsQuery,
  type MemberAnalytics,
  type TeamAnalytics,
} from '../insight-client.ts';
import { lokiCount, lokiQuery } from '../loki.ts';
import { addDays } from '../streak-client.ts';

/** How many earlier done days member 1's exercise habit gets on the bus. */
const SEEDED_DAYS = 3;

register('insights', async (ctx) => {
  const run = randomBytes(4).toString('hex');
  const correlation = (step: string) => `smoke-insights-${run}-${step}`;
  const today = utcToday();
  const week: AnalyticsQuery = { today, from: addDays(today, -6), to: today };
  const secrets: string[] = [];
  const correlations: string[] = [];

  let adminToken = '';
  let teamId = '';
  let soloTeamId = '';
  const members: SmokeUser[] = [];
  const habits: string[] = [];
  let solo: SmokeUser | undefined;
  let manager = '';

  const mine = async (token: string, query: AnalyticsQuery = week, correlationId?: string) => {
    const result = await insightApi.getMine(token, query, correlationId);
    expectEqual(result.status, 200, 'getMyAnalytics status');
    expectEqual(checkMemberAnalytics(result.body).join('; '), '', 'MemberAnalytics against insight.yaml');
    return result.body;
  };
  const teamOf = async (token: string, id: string, query: AnalyticsQuery = week) => {
    const result = await insightApi.getTeam(token, id, query);
    expectEqual(result.status, 200, 'getTeamAnalytics status');
    expectEqual(checkTeamAnalytics(result.body).join('; '), '', 'TeamAnalytics against insight.yaml');
    return result.body;
  };
  const createHabit = async (member: SmokeUser, activityType: string) => {
    const name = `smoke-habit-${randomBytes(6).toString('hex')}`;
    secrets.push(name);
    const created = await api('POST', HABITS_URL, { token: member.token, body: { name, activityType } });
    expectEqual(created.status, 201, 'create habit status');
    return ((await created.json()) as { id: string }).id;
  };
  const logToday = async (member: SmokeUser, habitId: string, step: string) => {
    const correlationId = correlation(step);
    correlations.push(correlationId);
    const response = await api('PUT', `${TRACKING_URL}/habits/${habitId}/entries/${today}`, { token: member.token, body: { status: 'done' }, correlationId });
    expect(response.status === 200 || response.status === 201, `log today: status ${response.status}`);
  };
  const exerciseToday = (body: TeamAnalytics) => body.activityTypes.find((t) => t.activityType === 'exercise')?.days.at(-1);
  const sleepToday = (body: TeamAnalytics) => body.activityTypes.find((t) => t.activityType === 'sleep')?.days.at(-1);

  // --- Setup ----------------------------------------------------------------------------------------
  await ctx.step('a fresh team with four members: three with an exercise habit, one with a sleep habit', async () => {
    adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    secrets.push(adminToken);
    teamId = await ensureTeam(adminToken, `Smoke Insights ${run}`);
    soloTeamId = await ensureTeam(adminToken, `Smoke Insights solo ${run}`);
    for (const type of ['exercise', 'exercise', 'exercise', 'sleep']) {
      const member = await registerSmokeUser(teamId, 'Smoke Analyst');
      secrets.push(member.token);
      members.push(member);
      habits.push(await createHabit(member, type));
    }
  });
  if (members.length !== 4) {
    return;
  }
  const [m1, m2, m3, m4] = members as [SmokeUser, SmokeUser, SmokeUser, SmokeUser];
  const [h1, h2, h3, h4] = habits as [string, string, string, string];

  // --- US1 (T028): own analytics through the pipeline ------------------------------------------------
  const seeds: Array<SeedInput & { eventId: string }> = [];
  await ctx.step(`member 1's ${SEEDED_DAYS} earlier done days are seeded on the bus, and today is logged through Tracking`, async () => {
    for (let back = SEEDED_DAYS; back >= 1; back--) {
      const input: SeedInput = {
        userId: m1.userId,
        teamId,
        habitId: h1,
        activityType: 'exercise',
        activityDate: addDays(today, -back),
        status: 'done',
        correlationId: correlation(`seed-${back}`),
      };
      const seeded = await seedActivityLogged(input);
      correlations.push(seeded.correlationId);
      seeds.push({ ...input, eventId: seeded.eventId, occurredAt: seeded.occurredAt });
    }
    await logToday(m1, h1, 'log-m1');
  });

  let m1Before: MemberAnalytics | undefined;
  await ctx.step('within 10 s member 1 reads the seeded days and today, a 100% rate and a streak trend ending at 4', async () => {
    const body = await waitUntil(() => mine(m1.token), (b: MemberAnalytics) => b.total.done === SEEDED_DAYS + 1, 'own analytics with every day');
    expectEqual(body.total.missed, 0, 'missed');
    expectEqual(body.total.completionRate, 100, 'completion rate');
    expectEqual(body.days.length, 7, 'days in the range');
    expectEqual(body.days.slice(-(SEEDED_DAYS + 1)).map((d) => d.done).join(','), '1,1,1,1', 'done per day');
    const exercise = body.activityTypes.find((t) => t.activityType === 'exercise');
    expect(exercise, 'exercise is missing from activityTypes');
    expectEqual(exercise.streakTrend.at(-1)?.streak, SEEDED_DAYS + 1, 'today\'s streak');
    expectEqual(exercise.longestRunInRange, SEEDED_DAYS + 1, 'longest run in the range');
    expectEqual(body.activityTypes.map((t) => t.activityType).join(','), ACTIVITY_TYPES.join(','), 'activity types');
    m1Before = body;
  });

  await ctx.step('another member reads only their own zeros', async () => {
    const body = await mine(m2.token);
    expectEqual(`${body.total.done},${body.total.missed}`, '0,0', 'member 2\'s totals');
  });

  // --- US2 (T041): the manager's team view -----------------------------------------------------------
  await ctx.step('a fifth account becomes the team\'s manager and signs in again', async () => {
    const account = await registerSmokeUser(teamId, 'Smoke Manager');
    secrets.push(account.token);
    const changed = await call('PUT', `/admin/users/${account.userId}/role`, { token: adminToken, body: { role: 'manager', managedTeamId: teamId } });
    expectEqual(changed.status, 200, 'set role status');
    manager = await signIn(account.email, account.password);
    secrets.push(manager);
  });
  if (!manager) {
    return;
  }

  await ctx.step('members 2 and 3 log today\'s exercise, member 4 today\'s sleep', async () => {
    await logToday(m2, h2, 'log-m2');
    await logToday(m3, h3, 'log-m3');
    await logToday(m4, h4, 'log-m4');
  });

  let managerView: TeamAnalytics | undefined;
  await ctx.step('within 10 s the manager reads today\'s exercise from 3 contributors, sleep withheld, and today\'s all-types figure equal to exercise', async () => {
    const body = await waitUntil(
      () => teamOf(manager, teamId),
      (b: TeamAnalytics) => exerciseToday(b)?.contributors === 3,
      'today\'s exercise bucket with 3 contributors',
    );
    expectEqual(JSON.stringify(exerciseToday(body)), JSON.stringify({ date: today, withheld: false, contributors: 3, done: 3, missed: 0, completionRate: 100 }), 'exercise today');
    expectEqual(sleepToday(body)?.withheld, true, 'sleep today withheld');
    expectEqual(JSON.stringify(body.days.at(-1)), JSON.stringify(exerciseToday(body)), 'today\'s all-types figure');
    expectEqual(uuidsIn(body).join(','), teamId.toLowerCase(), 'UUIDs in the team body');
    managerView = body;
  });

  await ctx.step('the manager is refused another team (403) and gets 404 for a member\'s path', async () => {
    const refused = await insightApi.getTeam(manager, soloTeamId, week);
    expectEqual(refused.status, 403, 'another team');
    const person = await getJson(`${INSIGHTS_URL}/users/${m1.userId}?${new URLSearchParams({ ...week })}`, manager);
    expectEqual(person.status, 404, '/api/insights/users/<member>');
  });

  await ctx.step('the administrator reads the team with the same figures', async () => {
    const body = await teamOf(adminToken, teamId);
    expectEqual(JSON.stringify(body), JSON.stringify(managerView), 'the administrator\'s body');
  });

  // --- US4 (T049): members see their own team --------------------------------------------------------
  await ctx.step('member 4 reads the team with the manager\'s figures, and is refused another team', async () => {
    const body = await teamOf(m4.token, teamId);
    expectEqual(JSON.stringify(body), JSON.stringify(managerView), 'member 4\'s body');
    expectEqual((await insightApi.getTeam(m4.token, soloTeamId, week)).status, 403, 'another team');
  });

  await ctx.step('the only member of a one-person team sees every team figure withheld', async () => {
    solo = await registerSmokeUser(soloTeamId, 'Smoke Soloist');
    secrets.push(solo.token);
    const habitId = await createHabit(solo, 'exercise');
    await logToday(solo, habitId, 'log-solo');
    await waitUntil(() => mine(solo!.token), (b: MemberAnalytics) => b.total.done === 1, 'the soloist\'s own day');
    const body = await teamOf(solo.token, soloTeamId);
    expect(body.total.withheld, 'the one-person team\'s total is shown');
    expect(body.days.every((d) => d.withheld) && body.activityTypes.every((t) => t.total.withheld && t.days.every((d) => d.withheld)), 'a figure is shown');
  });

  // --- US3 (T046): redelivery, logs and dead letters ----------------------------------------------
  await ctx.step('a seeded ActivityLogged delivered again changes nothing after 5 s', async () => {
    const first = seeds[0];
    expect(first && m1Before && managerView, 'nothing to compare');
    await seedActivityLogged({ ...first, correlationId: correlation('redeliver') });
    correlations.push(correlation('redeliver'));
    await new Promise((resolve) => setTimeout(resolve, 5000));
    expectEqual(JSON.stringify(await mine(m1.token)), JSON.stringify(m1Before), 'member 1\'s figures');
    expectEqual(JSON.stringify(await teamOf(manager, teamId)), JSON.stringify(managerView), 'the team\'s figures');
  });

  await ctx.step('Loki holds analytics-aggregator\'s event_processed under the log\'s correlation ID', async () => {
    const query = `{service_name="analytics-aggregator"} | correlationId="${correlation('log-m1')}" | eventName="event_processed"`;
    const deadline = Date.now() + 30_000;
    while ((await lokiQuery(query)).length === 0) {
      expect(Date.now() < deadline, `no analytics-aggregator entry reached Loki within 30 s (${query})`);
      await new Promise((resolve) => setTimeout(resolve, 1000));
    }
  });

  // --- Privacy (T050): the logs, the bus and the dead-letter queue -----------------------------------
  await ctx.step('no habit name or token in Loki, on the bus or in analytics-aggregator\'s dead-letter queue', async () => {
    for (const value of secrets) {
      expectEqual(await lokiCount(value), 0, 'Loki entries containing a habit name or token');
    }
    for (const id of correlations) {
      const events = JSON.stringify(await recentEvents(id));
      expect(!secrets.some((value) => events.includes(value)), `an event under ${id} holds a habit name or token`);
    }
    const letters = JSON.stringify(await deadLetters('analytics-aggregator'));
    expect(!secrets.some((value) => letters.includes(value)), 'a dead letter holds a habit name or token');
  });

  await ctx.step('no insight or analytics-aggregator entry holds an activity type or a status next to a user ID', async () => {
    const memberData = new RegExp(`\\b(?:${ACTIVITY_TYPES.join('|')}|done|missed)\\b`);
    for (const member of [...members, ...(solo ? [solo] : [])]) {
      // A user ID in the line text, or as the caller in the request scope's structured metadata.
      const queries = [
        `{service_name="insight"} |= "${member.userId}"`,
        `{service_name="insight"} | callerId="${member.userId}"`,
        `{service_name="analytics-aggregator"} |= "${member.userId}"`,
      ];
      for (const query of queries) {
        const service = query.includes('analytics-aggregator') ? 'analytics-aggregator' : 'insight';
        for (const { line, labels } of await lokiQuery(query)) {
          const text = `${line} ${JSON.stringify(labels)}`;
          expect(!memberData.test(text), `a ${service} entry holds member data next to a user ID: ${text.slice(0, 200)}`);
        }
      }
    }
  });

  await ctx.step('nothing from this run is in analytics-aggregator\'s dead-letter queue', async () => {
    const letters = await deadLetters('analytics-aggregator');
    const ours = letters.filter((m) => m.correlationId !== null && m.correlationId.startsWith(`smoke-insights-${run}`));
    expectEqual(ours.length, 0, 'dead letters from this run');
  });
});
