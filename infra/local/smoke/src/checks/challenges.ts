// Challenges, leaderboards and badges end to end (specs/005-challenges-leaderboards-badges quickstart
// sections 2 to 6; tasks T030, T043, T065, T080, T081). Two teams: three members in one, one in the
// other. The administrator creates an exercise challenge starting today with target 1, so one done day
// reaches the target. Earlier days for the streak badge are seeded on the bus, because slice 4's
// logging window doesn't allow them on a new habit; today always goes through Tracking.
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual } from '../assert.ts';
import { deadLetters, seedActivityLogged } from '../bus-seed.ts';
import { challengeApi, ensureTeam, waitUntil, type Badge, type Challenge, type Leaderboard, type Progress } from '../challenge-client.ts';
import { checkEvent, loadSchema } from '../event-schema.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday, waitForEvent, type ReceivedEvent } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, claims, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import { lokiCount, lokiQuery } from '../loki.ts';
import { addDays, waitForStreak } from '../streak-client.ts';

/** The two teams the check uses, created once and reused by every run. */
const TEAM_OF_THREE = 'Smoke Challenges A';
const TEAM_OF_ONE = 'Smoke Challenges B';

register('challenges', async (ctx) => {
  const run = randomBytes(4).toString('hex');
  const correlation = (step: string) => `smoke-challenges-${run}-${step}`;
  const today = utcToday();
  const secrets: string[] = [];
  const correlations: string[] = [];
  const joinedSchema = loadSchema('challenge-joined');
  const progressSchema = loadSchema('challenge-progress-updated');
  const badgeSchema = loadSchema('badge-awarded');

  let adminToken = '';
  let teamA = '';
  let teamB = '';
  const members: SmokeUser[] = [];
  let active: Challenge | undefined;
  let upcoming: Challenge | undefined;

  const newChallenge = (startInDays: number, days: number, target: number) => {
    const name = `smoke-challenge-${randomBytes(6).toString('hex')}`;
    const description = `smoke-description-${randomBytes(6).toString('hex')}`;
    secrets.push(name, description);
    return {
      name,
      description,
      activityType: 'exercise',
      startDate: addDays(today, startInDays),
      endDate: addDays(today, startInDays + days - 1),
      target,
    };
  };

  // --- US1 (T030): an administrator sets up challenges ------------------------------------------------
  await ctx.step('the administrator signs in; two teams exist; three members join one and one the other', async () => {
    adminToken = await signIn(ADMIN_EMAIL, await adminPassword());
    secrets.push(adminToken);
    teamA = await ensureTeam(adminToken, TEAM_OF_THREE);
    teamB = await ensureTeam(adminToken, TEAM_OF_ONE);
    for (const team of [teamA, teamA, teamA, teamB]) {
      const member = await registerSmokeUser(team, 'Smoke Challenger');
      secrets.push(member.token);
      members.push(member);
    }
    expectEqual(claims(members[3]!.token).team_id, teamB, 'the fourth member\'s team');
  });
  if (members.length !== 4) {
    return;
  }
  const [m1, m2, m3, m4] = members as [SmokeUser, SmokeUser, SmokeUser, SmokeUser];

  await ctx.step('the administrator creates an exercise challenge starting today (target 1) and one starting in 7 days', async () => {
    const first = await challengeApi.create(adminToken, today, newChallenge(0, 30, 1));
    expectEqual(first.status, 201, 'create status');
    expectEqual(first.body.status, 'active', 'status of the challenge starting today');
    expectEqual(first.body.lastDayToJoin, addDays(today, 29), 'lastDayToJoin');
    expect(!('createdBy' in first.body), 'the challenge carries its creator');
    active = first.body;
    const second = await challengeApi.create(adminToken, today, newChallenge(7, 14, 3));
    expectEqual(second.status, 201, 'create status');
    upcoming = second.body;
  });
  if (!active || !upcoming) {
    return;
  }
  const challengeId = active.id;

  await ctx.step('a member\'s list shows them as active and upcoming', async () => {
    const listed = await challengeApi.list(m1.token, { today, status: ['active', 'upcoming'], activityType: 'exercise', pageSize: '100' });
    expectEqual(listed.status, 200, 'list status');
    expectEqual(listed.body.items.find((c) => c.id === challengeId)?.status, 'active', 'status of the first');
    expectEqual(listed.body.items.find((c) => c.id === upcoming!.id)?.status, 'upcoming', 'status of the second');
  });

  await ctx.step('a member gets 403 on create', async () => {
    const refused = await challengeApi.create(m1.token, today, newChallenge(0, 10, 1));
    expectEqual(refused.status, 403, 'create status for a member');
  });

  await ctx.step('an end before the start gives 400 with errors.endDate', async () => {
    const body = { ...newChallenge(5, 1, 1), endDate: addDays(today, 4) };
    const refused = await challengeApi.create(adminToken, today, body);
    expectEqual(refused.status, 400, 'status');
    expect('endDate' in ((refused.body as { errors?: object }).errors ?? {}), 'errors.endDate is missing');
  });

  await ctx.step('an empty challenge can be deleted, and then gives 404', async () => {
    const created = await challengeApi.create(adminToken, today, newChallenge(1, 5, 1));
    expectEqual(created.status, 201, 'create status');
    expectEqual((await challengeApi.remove(adminToken, created.body.id)).status, 204, 'delete status');
    expectEqual((await challengeApi.get(m1.token, created.body.id, today)).status, 404, 'read after delete');
  });

  // --- US2 (T043): members join ----------------------------------------------------------------------
  const joins: string[] = [];
  await ctx.step('each member joins the active challenge (201); one joins again (200, same body)', async () => {
    for (const [i, member] of members.entries()) {
      const joined = await challengeApi.join(member.token, challengeId, today, correlation(`join-${i}`));
      expectEqual(joined.status, 201, `join status for member ${i + 1}`);
      expectEqual(joined.body.joinedOn, today, 'joinedOn');
      joins.push(joined.correlationId ?? '');
      correlations.push(joined.correlationId ?? '');
    }
    const again = await challengeApi.join(m1.token, challengeId, today, correlation('join-again'));
    expectEqual(again.status, 200, 'repeat join status');
    expectEqual(JSON.stringify(again.body), JSON.stringify({ challengeId, joinedOn: today }), 'repeat join body');
    const read = await challengeApi.get(m1.token, challengeId, today);
    expect(read.body.joined && !read.body.canJoin, 'the challenge reads as joined');
  });

  await ctx.step('each ChallengeJoined is on the bus under its PUT\'s X-Correlation-ID and matches its schema', async () => {
    expectEqual(joins.length, 4, 'joins');
    for (const [i, id] of joins.entries()) {
      expectEqual(id, correlation(`join-${i}`), 'the echoed X-Correlation-ID');
      const event = await waitForEvent(id, 'ChallengeJoined');
      expectEqual(checkEvent(joinedSchema, event).join('; '), '', 'ChallengeJoined against its schema');
      expectEqual(event.detail.data.challengeId, challengeId, 'challengeId');
      expectEqual(event.detail.data.userId, members[i]!.userId, 'userId');
      expectEqual(event.detail.data.joinedOn, today, 'joinedOn');
    }
    const repeats = (await recentEvents(correlation('join-again'))).filter((e) => e.detailType === 'ChallengeJoined');
    expectEqual(repeats.length, 0, 'ChallengeJoined events for the repeat join');
  });

  await ctx.step('the administrator can\'t delete the joined challenge (409)', async () => {
    const refused = await challengeApi.remove(adminToken, challengeId);
    expectEqual(refused.status, 409, 'delete status');
    expectEqual((refused.body as { detail?: string }).detail, 'People have joined this challenge, so it can\'t be deleted.', 'detail');
  });

  // --- US3 (T065): progress and the leaderboard -------------------------------------------------------
  let habitId = '';
  const log = async (day: string, status: 'done' | 'missed', correlationId: string) => {
    correlations.push(correlationId);
    const response = await api('PUT', `${TRACKING_URL}/habits/${habitId}/entries/${day}`, { token: m1.token, body: { status }, correlationId });
    expect(response.status === 200 || response.status === 201, `log ${day} as ${status}: status ${response.status}`);
  };
  const progressOf = (token: string) =>
    challengeApi.progress(token, challengeId).then((r) => {
      expectEqual(r.status, 200, 'getMyProgress status');
      return r.body;
    });
  const boardFor = (token: string) =>
    challengeApi.leaderboard(token, challengeId, today).then((r) => {
      expectEqual(r.status, 200, 'getLeaderboard status');
      return r.body;
    });
  const rowOf = (board: Leaderboard, team: string) => board.teams.find((t) => t.teamId === team);

  await ctx.step('once the joins are processed, the leaderboard lists both teams with nothing counted', async () => {
    const board = await waitUntil(
      () => boardFor(m1.token),
      (b: Leaderboard) => rowOf(b, teamA)?.participants === 3 && rowOf(b, teamB) !== undefined,
      'both teams on the leaderboard',
    );
    expectEqual(rowOf(board, teamA)?.score, 0, 'the team\'s score before any log');
  });

  await ctx.step('member 1 creates an exercise habit and logs today as done: 1 of 1 (100%) within 10 s', async () => {
    const name = `smoke-habit-${randomBytes(6).toString('hex')}`;
    secrets.push(name);
    const created = await api('POST', HABITS_URL, { token: m1.token, body: { name, activityType: 'exercise' } });
    expectEqual(created.status, 201, 'create habit status');
    habitId = ((await created.json()) as { id: string }).id;
    await log(today, 'done', correlation('log-done'));
    await waitUntil(() => progressOf(m1.token), (p: Progress) => p.countedDays === 1 && p.percentComplete === 100, 'progress 1 of 1');
  });
  if (!habitId) {
    return;
  }

  await ctx.step('the leaderboard ranks the three-member team at 33% with score 1 and 3 participants', async () => {
    const board = await waitUntil(() => boardFor(m1.token), (b: Leaderboard) => rowOf(b, teamA)?.score === 1, 'the team\'s score 1');
    expectEqual(board.results, 'live', 'results');
    expectEqual(JSON.stringify(rowOf(board, teamA)), JSON.stringify({ teamId: teamA, ranked: true, rank: 1, percentComplete: 33, score: 1, participants: 3 }), 'team of three');
  });

  await ctx.step('the one-member team is unranked with every figure null, also for its own member', async () => {
    for (const token of [m1.token, m4.token]) {
      const row = rowOf(await boardFor(token), teamB);
      expectEqual(JSON.stringify(row), JSON.stringify({ teamId: teamB, ranked: false, rank: null, percentComplete: null, score: null, participants: null }), 'team of one');
    }
  });

  await ctx.step('ChallengeProgressUpdated is on the bus under the log\'s X-Correlation-ID and matches its schema', async () => {
    const event = await waitForEvent(correlation('log-done'), 'ChallengeProgressUpdated');
    expectEqual(checkEvent(progressSchema, event).join('; '), '', 'ChallengeProgressUpdated against its schema');
    expectEqual(
      JSON.stringify(event.detail.data),
      JSON.stringify({ challengeId, teamId: teamA, score: 1, percentComplete: 33, participants: 3 }),
      'data',
    );
  });

  await ctx.step('other members read their own zeros, never member 1\'s progress', async () => {
    for (const token of [m2.token, m3.token, m4.token]) {
      const progress = await progressOf(token);
      expectEqual(`${progress.countedDays},${progress.percentComplete}`, '0,0', 'another member\'s progress');
    }
  });

  await ctx.step('today changed to missed: progress and the team return to 0', async () => {
    await log(today, 'missed', correlation('log-missed'));
    await waitUntil(() => progressOf(m1.token), (p: Progress) => p.countedDays === 0 && p.percentComplete === 0, 'progress 0');
    const board = await waitUntil(() => boardFor(m1.token), (b: Leaderboard) => rowOf(b, teamA)?.score === 0, 'the team\'s score 0');
    expectEqual(rowOf(board, teamA)?.percentComplete, 0, 'team percent');
  });

  // --- US4 (T080): badges -----------------------------------------------------------------------------
  const badgesOf = (token: string) =>
    challengeApi.badges(token).then((r) => {
      expectEqual(r.status, 200, 'getMyBadges status');
      return r.body.badges;
    });
  const earned = (badges: Badge[], id: string) => badges.find((b) => b.badgeId === id)?.earnedOn ?? null;

  await ctx.step('member 1 holds first-step and challenge-finisher from today, kept after the change to missed', async () => {
    const badges = await waitUntil(() => badgesOf(m1.token), (b: Badge[]) => earned(b, 'challenge-finisher') !== null, 'challenge-finisher');
    expectEqual(earned(badges, 'first-step'), today, 'first-step earned on');
    expectEqual(earned(badges, 'challenge-finisher'), today, 'challenge-finisher earned on');
    expectEqual(badges.length, 5, 'catalog size');
  });

  await ctx.step('six earlier done days are seeded on the bus; the streak reads 0, 6', async () => {
    for (let back = 6; back >= 1; back--) {
      const seeded = await seedActivityLogged({
        userId: m1.userId,
        teamId: teamA,
        habitId,
        activityType: 'exercise',
        activityDate: addDays(today, -back),
        status: 'done',
        correlationId: correlation(`seed-${back}`),
      });
      correlations.push(seeded.correlationId);
    }
    await waitForStreak(m1.token, habitId, today, { currentStreak: 0, longestStreak: 6 }, 30_000);
  });

  await ctx.step('today logged done again: 1 of 1 again, one-week-strong within 10 s, and no second first-step or challenge-finisher', async () => {
    await log(today, 'done', correlation('log-done-again'));
    await waitUntil(() => progressOf(m1.token), (p: Progress) => p.countedDays === 1, 'progress 1 of 1 again');
    await waitUntil(() => badgesOf(m1.token), (b: Badge[]) => earned(b, 'one-week-strong') !== null, 'one-week-strong');
    const again = (await recentEvents(correlation('log-done-again'))).filter((e) => e.detailType === 'BadgeAwarded');
    expect(!again.some((e) => e.detail.data.badgeId === 'first-step' || e.detail.data.badgeId === 'challenge-finisher'), 'a held badge was awarded again');
  });

  await ctx.step('a habit marked completed earns goal-achieved', async () => {
    const response = await api('PUT', `${HABITS_URL}/${habitId}/status`, { token: m1.token, body: { status: 'completed' }, correlationId: correlation('complete') });
    expectEqual(response.status, 200, 'complete status');
    correlations.push(correlation('complete'));
    await waitUntil(() => badgesOf(m1.token), (b: Badge[]) => earned(b, 'goal-achieved') !== null, 'goal-achieved');
  });

  await ctx.step('each award matches one BadgeAwarded under its cause, valid against its schema and without badge text', async () => {
    const causes: Array<[string, string]> = [
      ['first-step', correlation('log-done')],
      ['challenge-finisher', correlation('log-done')],
      ['one-week-strong', correlation('log-done-again')],
      ['goal-achieved', correlation('complete')],
    ];
    const catalog = await badgesOf(m1.token);
    for (const [badgeId, cause] of causes) {
      const awards = await waitUntil(
        async () => (await recentEvents(cause)).filter((e) => e.detailType === 'BadgeAwarded' && e.detail.data.badgeId === badgeId),
        (found: ReceivedEvent[]) => found.length > 0,
        `BadgeAwarded ${badgeId}`,
      );
      expectEqual(awards.length, 1, `BadgeAwarded ${badgeId} events`);
      expectEqual(checkEvent(badgeSchema, awards[0]!).join('; '), '', 'BadgeAwarded against its schema');
      expectEqual(JSON.stringify(awards[0]!.detail.data), JSON.stringify({ userId: m1.userId, badgeId }), 'data');
      const text = JSON.stringify(awards[0]);
      for (const badge of catalog) {
        expect(!text.includes(badge.name) && !text.includes(badge.description), 'a BadgeAwarded holds badge text');
      }
    }
  });

  await ctx.step('another member\'s getMyBadges shows none earned', async () => {
    const badges = await badgesOf(m4.token);
    expect(badges.every((b) => b.earnedOn === null), `member 4 holds ${badges.filter((b) => b.earnedOn).map((b) => b.badgeId).join(', ')}`);
  });

  // --- Privacy (T081): the logs, the bus and the dead-letter queue -----------------------------------
  await ctx.step('Loki holds the join, the delivery, the processing and the standing under their correlation IDs', async () => {
    const deadline = Date.now() + 30_000;
    const wanted: Array<[string, string]> = [
      // The .NET services' OTLP entries carry no eventName attribute, so match challenge_joined by its message.
      ['challenge', `{service_name="challenge"} | correlationId="${joins[0]}" |= "joined (enrollment"`],
      ['event-dispatcher', `{service_name="event-dispatcher"} | correlationId="${correlation('log-done')}" | eventName="event_delivered"`],
      ['challenge-processor', `{service_name="challenge-processor"} | correlationId="${correlation('log-done')}" | eventName="event_processed"`],
      ['challenge-processor', `{service_name="challenge-processor"} | correlationId="${correlation('log-done')}" | eventName="standing_updated"`],
    ];
    for (const [service, query] of wanted) {
      while ((await lokiQuery(query)).length === 0) {
        expect(Date.now() < deadline, `no ${service} log entry reached Loki within 30 s (${query})`);
        await new Promise((resolve) => setTimeout(resolve, 1000));
      }
    }
  });

  await ctx.step('no challenge name or description, habit name or token in Loki or on the bus', async () => {
    for (const value of secrets) {
      expectEqual(await lokiCount(value), 0, 'Loki entries containing a name, description or token');
    }
    for (const id of correlations) {
      const events = JSON.stringify(await recentEvents(id));
      expect(!secrets.some((value) => events.includes(value)), `an event under ${id} holds a name, description or token`);
    }
  });

  await ctx.step('nothing from this run is in challenge-processor\'s dead-letter queue', async () => {
    const letters = await deadLetters('challenge-processor');
    const ours = letters.filter((m) => m.correlationId !== null && m.correlationId.startsWith(`smoke-challenges-${run}`));
    expectEqual(ours.length, 0, 'dead letters from this run');
  });
});
