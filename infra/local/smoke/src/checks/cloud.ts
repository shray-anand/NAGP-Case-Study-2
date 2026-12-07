// The cloud check (specs/008-aws-deployment contracts/cloud-verification.md, tasks T057, T074, T081):
// a deployment in AWS verified from the deployer's host through its public endpoints and AWS APIs.
// Named-only; `npm run verify -w @teampulse/aws` sets its environment. The AWS SDK is imported only
// when the check runs, so the Compose smoke image, which has no node_modules, still loads every check.
import { randomBytes, randomUUID } from 'node:crypto';
import { lookup } from 'node:dns/promises';
import { connect } from 'node:net';
import { register } from '../registry.ts';
import { GATEWAY_URL, expect, expectEqual, sleep } from '../assert.ts';
import { challengeApi, ensureTeam, waitUntil } from '../challenge-client.ts';
import { HABITS_URL, TRACKING_URL, api, utcToday } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, call, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import { INSIGHTS_URL, getJson, insightApi, type AnalyticsQuery, type MemberAnalytics, type TeamAnalytics } from '../insight-client.ts';
import type { NotificationEntry } from '../notifications.ts';
import { loadSchedule, reminderMessage } from '../reminder-message.ts';
import { addDays, readStreak } from '../streak-client.ts';

/** The response fields of the OpenAPI schemas the walkthrough reads (additionalProperties false). */
const FIELDS = {
  Account: ['id', 'email', 'displayName', 'role', 'team', 'managedTeam'],
  Habit: ['id', 'name', 'description', 'activityType', 'visibility', 'status', 'createdAt', 'completedOn', 'archivedAt', 'ownedByCaller'],
  ActivityEntry: ['id', 'habitId', 'activityType', 'activityDate', 'status', 'previousStatus', 'updatedAt'],
  ActivityEntryPage: ['items', 'page', 'pageSize', 'total'],
} as const;

/** The data subnets, 10.0.4.0/23 (data-model.md section 4). */
const DATA_SUBNETS = { first: ipv4('10.0.4.0'), last: ipv4('10.0.5.255') };

register('cloud', async (ctx) => {
  const env = cloudEnvironment();
  const run = randomBytes(4).toString('hex');
  const today = utcToday();
  const week: AnalyticsQuery = { today, from: today, to: today };
  const timings: number[] = [];
  const timed = async <T>(request: () => Promise<T>): Promise<T> => {
    const started = performance.now();
    try {
      return await request();
    } finally {
      timings.push(performance.now() - started);
    }
  };

  // --- Step 1: the app over the edge ------------------------------------------------------------------
  // D36: behind CloudFront the app is HTTPS; with the ALB as the edge it is plain HTTP.
  const scheme = env.edge === 'cloudfront' ? 'https://' : 'http://';
  await ctx.step(`1 the app answers over ${scheme.slice(0, -3).toUpperCase()}, a deep link included`, async () => {
    expect(GATEWAY_URL.startsWith(scheme), `GATEWAY_URL is not an ${scheme} URL`);
    for (const path of ['/', '/habits/team']) {
      const response = await timed(() => fetch(`${GATEWAY_URL}${path}`, { redirect: 'manual', signal: AbortSignal.timeout(10_000) }));
      expectEqual(response.status, 200, `GET ${path} status`);
      expect((response.headers.get('content-type') ?? '').startsWith('text/html'), `GET ${path} is not HTML`);
      expect((await response.text()).includes('/_app/'), `GET ${path} is not the app's page`);
    }
  });

  // --- Step 2: the administrator through the edge ----------------------------------------------------
  let adminToken = '';
  await ctx.step(`2 the administrator signs in and reads /api/identity/me through ${env.edge === 'cloudfront' ? 'CloudFront' : 'the ALB'}`, async () => {
    const password = await adminPassword();
    adminToken = await timed(() => signIn(ADMIN_EMAIL, password));
    const me = await timed(() => call('GET', '/me', { token: adminToken }));
    expectEqual(me.status, 200, 'GET /api/identity/me status');
    const body = (await me.json()) as Record<string, unknown>;
    expectFields(body, FIELDS.Account, 'Account');
    expectEqual(body.email, ADMIN_EMAIL, 'email');
    expectEqual(body.role, 'admin', 'role');
  });
  if (!adminToken) {
    return;
  }

  // --- Step 3: two teams, their members and a manager ------------------------------------------------
  let teamId = '';
  let soloTeamId = '';
  const members: SmokeUser[] = [];
  const memberHabits: string[] = [];
  let solo: SmokeUser | undefined;
  let manager = '';
  await ctx.step(`3 team "Cloud ${run}" with ${env.pipelineMembers} members and a manager, and a one-member team`, async () => {
    teamId = await ensureTeam(adminToken, `Cloud ${run}`);
    soloTeamId = await ensureTeam(adminToken, `Cloud solo ${run}`);
    for (let i = 0; i < env.pipelineMembers; i++) {
      const member = await registerSmokeUser(teamId, 'Cloud Member');
      members.push(member);
      memberHabits.push(await createHabit(member.token, 'exercise'));
    }
    const account = await registerSmokeUser(teamId, 'Cloud Manager');
    const changed = await call('PUT', `/admin/users/${account.userId}/role`, { token: adminToken, body: { role: 'manager', managedTeamId: teamId } });
    expectEqual(changed.status, 200, 'set role status');
    manager = await signIn(account.email, account.password);
    solo = await registerSmokeUser(soloTeamId, 'Cloud Soloist');
  });
  if (!solo || !manager || members.length !== env.pipelineMembers) {
    return;
  }
  const soloist = solo;

  // --- Step 4: the walkthrough -----------------------------------------------------------------------
  await ctx.step('4 walkthrough: create a habit, log done, missed, done, complete it, read the history', async () => {
    const created = await timed(() =>
      api('POST', HABITS_URL, { token: soloist.token, body: { name: `cloud-habit-${randomBytes(6).toString('hex')}`, activityType: 'exercise' } }),
    );
    expectEqual(created.status, 201, 'create habit status');
    const habit = (await created.json()) as Record<string, unknown>;
    expectFields(habit, FIELDS.Habit, 'Habit');
    const habitId = habit.id as string;
    const entryUrl = `${TRACKING_URL}/habits/${habitId}/entries/${today}`;
    for (const [status, expected] of [['done', 201], ['missed', 200], ['done', 200]] as const) {
      const logged = await timed(() => api('PUT', entryUrl, { token: soloist.token, body: { status } }));
      expectEqual(logged.status, expected, `log ${status} status`);
      const entry = (await logged.json()) as Record<string, unknown>;
      expectFields(entry, FIELDS.ActivityEntry, 'ActivityEntry');
      expectEqual(entry.status, status, 'entry status');
    }
    const completed = await timed(() => api('PUT', `${HABITS_URL}/${habitId}/status`, { token: soloist.token, body: { status: 'completed' } }));
    expectEqual(completed.status, 200, 'complete habit status');
    const completedHabit = (await completed.json()) as Record<string, unknown>;
    expectFields(completedHabit, FIELDS.Habit, 'Habit');
    expectEqual(completedHabit.status, 'completed', 'habit status');
    const history = await timed(() => api('GET', `${TRACKING_URL}/entries?${new URLSearchParams({ habitId })}`, { token: soloist.token }));
    expectEqual(history.status, 200, 'history status');
    const page = (await history.json()) as { items: Record<string, unknown>[] } & Record<string, unknown>;
    expectFields(page, FIELDS.ActivityEntryPage, 'ActivityEntryPage');
    expectEqual(page.items.length, 1, 'entries in the history');
    expectFields(page.items[0]!, FIELDS.ActivityEntry, 'ActivityEntry');
    expectEqual(`${page.items[0]!.status}/${page.items[0]!.previousStatus}`, 'done/missed', 'the entry');
  });
  await ctx.step('4 the p95 of every request of steps 1, 2 and 4 is under 2 s (SC-004)', () => {
    const p95 = percentile(timings, 95);
    expect(p95 < 2000, `p95 ${Math.round(p95)} ms over ${timings.length} requests`);
  });

  // --- Step 5: the pipeline --------------------------------------------------------------------------
  const sinceMs = Date.now() - 60_000;
  let challengeId = '';
  await ctx.step('5 the members join a challenge on their habits\' activity type', async () => {
    const created = await challengeApi.create(adminToken, today, {
      name: `cloud-challenge-${run}`,
      description: `cloud-description-${run}`,
      activityType: 'exercise',
      startDate: today,
      endDate: addDays(today, 29),
      target: 5,
    });
    expectEqual(created.status, 201, 'create challenge status');
    challengeId = created.body.id;
    for (const member of members) {
      const joined = await challengeApi.join(member.token, challengeId, today);
      expectEqual(joined.status, 201, 'join status');
    }
  });
  if (!challengeId) {
    return;
  }

  let lastLogAt = 0;
  await ctx.step('5 each member\'s day reaches their streak, progress, first-step and analytics: p95 under 10 s, all within 30 s (SC-003)', async () => {
    const durations = await Promise.all(
      members.map(async (member, i) => {
        const logged = await api('PUT', `${TRACKING_URL}/habits/${memberHabits[i]}/entries/${today}`, { token: member.token, body: { status: 'done' } });
        expectEqual(logged.status, 201, 'log status');
        const loggedAt = performance.now();
        lastLogAt = Math.max(lastLogAt, Date.now());
        await pipelineSettled(member.token, memberHabits[i]!, challengeId, today, week, 30_000);
        return performance.now() - loggedAt;
      }),
    );
    const p95 = percentile(durations, 95);
    expect(p95 < 10_000, `p95 ${Math.round(p95)} ms over ${durations.length} members`);
    expect(Math.max(...durations) < 30_000, `slowest member ${Math.round(Math.max(...durations))} ms`);
  });

  await ctx.step('5 within 10 s of the last log, the leaderboard ranks the team and its bucket is shown; the solo team\'s stays withheld', async () => {
    const deadline = lastLogAt + 10_000;
    await waitUntil(
      () => challengeApi.leaderboard(adminToken, challengeId, today),
      (r) => r.status === 200 && r.body.teams.some((t) => t.teamId === teamId && t.score !== null),
      'the team with a score on the leaderboard',
      Math.max(deadline - Date.now(), 1000),
    );
    await waitUntil(
      async () => (await insightApi.getTeam(manager, teamId, week)).body as TeamAnalytics,
      (body) => body?.days?.at(-1)?.withheld === false,
      'the team\'s bucket for today',
      Math.max(deadline - Date.now(), 1000),
    );
    const soloTeam = await insightApi.getTeam(soloist.token, soloTeamId, week);
    expectEqual(soloTeam.status, 200, 'solo team status');
    expect(soloTeam.body.total.withheld && soloTeam.body.days.every((d) => d.withheld), 'a one-member team\'s figure is shown');
  });

  // --- Step 6: notification entries in their own log group -------------------------------------------
  await ctx.step('6 each member has exactly one challenge-joined and one badge-awarded entry within 30 s, in no service log group', async () => {
    const logs = await import('../cloud-logs.ts');
    const deadline = Date.now() + 30_000;
    let sample: NotificationEntry | undefined;
    for (const member of members) {
      const entries = await logs.waitForCloudEntries(
        member.userId,
        sinceMs,
        (e) => count(e, 'challenge-joined') >= 1 && count(e, 'badge-awarded') >= 1,
        'a member\'s challenge-joined and badge-awarded entries',
        Math.max(deadline - Date.now(), 1000),
      );
      expectEqual(count(entries, 'challenge-joined'), 1, 'challenge-joined entries');
      expectEqual(count(entries, 'badge-awarded'), 1, 'badge-awarded entries');
      sample ??= entries.find((e) => e.kind === 'badge-awarded');
    }
    expectEqual((await logs.serviceGroupsHolding(sample!.notificationId, sinceMs)).join(','), '', 'service log groups holding an entry');
  });

  // --- Step 7: a reminder run --------------------------------------------------------------------------
  await ctx.step('7 a reminder run reaches the member with an open habit within 60 s, and no one else', async () => {
    const logs = await import('../cloud-logs.ts');
    const { SQSClient, SendMessageCommand } = await import('@aws-sdk/client-sqs');
    await createHabit(soloist.token, 'exercise');
    const id = randomUUID();
    const account = new URL(env.queueUrl).pathname.split('/')[1]!;
    const body = reminderMessage(loadSchedule('reminder-due-daily'), { id, date: today, account, region: env.region });
    await new SQSClient({ region: env.region }).send(new SendMessageCommand({ QueueUrl: env.queueUrl, MessageBody: JSON.stringify(body) }));
    const reminders = (e: NotificationEntry[]) => e.filter((n) => n.kind === 'reminder' && n.correlationId === id);
    await logs.waitForCloudEntries(soloist.userId, sinceMs, (e) => reminders(e).length >= 1, 'the soloist\'s reminder', 60_000);
    await sleep(5000);
    expectEqual(reminders(await logs.cloudEntries(soloist.userId, sinceMs)).length, 1, 'the soloist\'s reminders');
    for (const member of members) {
      expectEqual(reminders(await logs.cloudEntries(member.userId, sinceMs)).length, 0, 'reminders for a member with nothing open');
    }
  });

  // --- Step 8: privacy -----------------------------------------------------------------------------------
  await ctx.step('8 the manager is refused every individual read and reads the team aggregate', async () => {
    const member = members[0]!;
    const habitId = memberHabits[0]!;
    const individual = [
      `${INSIGHTS_URL}/users/${member.userId}?${new URLSearchParams({ ...week })}`,
      `${HABITS_URL}/${habitId}`,
      `${TRACKING_URL}/habits/${habitId}/streak?${new URLSearchParams({ today })}`,
      `${TRACKING_URL}/entries?${new URLSearchParams({ habitId })}`,
      `${INSIGHTS_URL}/teams/${soloTeamId}?${new URLSearchParams({ ...week })}`,
    ];
    for (const url of individual) {
      const result = await getJson<unknown>(url, manager);
      const path = new URL(url).pathname.replace(/[0-9a-f-]{36}/gi, '{id}');
      if (path === '/api/tracking/entries') {
        // The list is always the caller's own: the member's habit matches nothing.
        expectEqual(result.status, 200, `${path} status`);
        expectEqual((result.body as { items: unknown[] }).items.length, 0, `${path} items`);
      } else if (path === '/api/tracking/habits/{id}/streak') {
        // The streak is read under the caller's own ID (tracking.yaml): another person's habit gets
        // zeros, like no data, while the member's own streak is at least 1 (step 5).
        expectEqual(result.status, 200, `${path} status`);
        const streak = result.body as { currentStreak: number; longestStreak: number };
        expectEqual(`${streak.currentStreak},${streak.longestStreak}`, '0,0', `${path} values`);
      } else {
        expect(result.status === 403 || result.status === 404, `${path}: expected 403 or 404, got ${result.status}`);
      }
    }
    expectEqual((await insightApi.getTeam(manager, teamId, week)).status, 200, 'the team aggregate status');
  });

  // --- Step 9: the front door only ---------------------------------------------------------------------
  // D36: with the ALB as the edge, it is the front door, so only the task addresses are checked.
  const frontDoor = env.edge === 'cloudfront' ? 'the ALB and the task addresses refuse' : 'the task addresses refuse';
  await ctx.step(`9 ${frontDoor} direct calls within 5 s (SC-005)`, async () => {
    if (env.edge === 'cloudfront') {
      let answered: number | undefined;
      try {
        answered = (await fetch(`${env.albUrl}/api/identity/me`, { signal: AbortSignal.timeout(5000), redirect: 'manual' })).status;
      } catch {
        answered = undefined;
      }
      expectEqual(answered, undefined, 'a direct call to the ALB answered with a status');
    }
    for (const address of env.taskAddresses) {
      expectEqual(await tcpConnects(address, 8080, 5000), false, `a TCP connection to a task on 8080`);
    }
  });

  // --- Step 10: the database is private ----------------------------------------------------------------
  await ctx.step('10 the database endpoint resolves only into the data subnets', async () => {
    const addresses = await lookup(env.databaseEndpoint, { all: true, family: 4 });
    expect(addresses.length > 0, 'the database endpoint resolves to nothing');
    for (const { address } of addresses) {
      const value = ipv4(address);
      expect(value >= DATA_SUBNETS.first && value <= DATA_SUBNETS.last, 'the database endpoint resolves outside 10.0.4.0/23');
    }
  });
});

/** The environment of contracts/cloud-verification.md, checked before any step. */
function cloudEnvironment() {
  const required = (name: string): string => {
    const value = process.env[name];
    expect(value, `${name} is not set: run the check through npm run verify -w @teampulse/aws`);
    return value;
  };
  required('GATEWAY_URL');
  required('INITIAL_ADMIN_PASSWORD');
  required('NOTIFICATION_LOG_GROUP');
  const edge = process.env.CLOUD_EDGE ?? 'cloudfront';
  expect(edge === 'alb' || edge === 'cloudfront', 'CLOUD_EDGE must be "alb" or "cloudfront"');
  const pipelineMembers = Number(process.env.CLOUD_PIPELINE_MEMBERS ?? '10');
  expect(Number.isInteger(pipelineMembers) && pipelineMembers >= 3, 'CLOUD_PIPELINE_MEMBERS must be an integer of at least 3');
  return {
    edge,
    albUrl: required('CLOUD_ALB_URL'),
    taskAddresses: (process.env.CLOUD_TASK_ADDRESSES ?? '').split(',').filter((a) => a !== ''),
    databaseEndpoint: required('CLOUD_DATABASE_ENDPOINT'),
    queueUrl: required('NOTIFICATION_QUEUE_URL'),
    region: required('AWS_REGION'),
    pipelineMembers,
  };
}

/** Creates a private habit and returns its ID. */
async function createHabit(token: string, activityType: string): Promise<string> {
  const created = await api('POST', HABITS_URL, { token, body: { name: `cloud-habit-${randomBytes(6).toString('hex')}`, activityType } });
  expectEqual(created.status, 201, 'create habit status');
  return ((await created.json()) as { id: string }).id;
}

/** Polls a member's own reads until the day shows in each of them (step 5). */
async function pipelineSettled(token: string, habitId: string, challengeId: string, today: string, week: AnalyticsQuery, timeoutMs: number): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  const pending = new Set(['streak', 'progress', 'first-step', 'analytics']);
  for (;;) {
    if (pending.has('streak') && (await readStreak(token, habitId, today)).currentStreak >= 1) {
      pending.delete('streak');
    }
    if (pending.has('progress')) {
      const progress = await challengeApi.progress(token, challengeId);
      if (progress.status === 200 && progress.body.countedDays >= 1) {
        pending.delete('progress');
      }
    }
    if (pending.has('first-step')) {
      const badges = await challengeApi.badges(token);
      if (badges.status === 200 && badges.body.badges.some((b) => b.badgeId === 'first-step' && b.earnedOn !== null)) {
        pending.delete('first-step');
      }
    }
    if (pending.has('analytics')) {
      const mine = await insightApi.getMine(token, week);
      if (mine.status === 200 && (mine.body as MemberAnalytics).total.done >= 1) {
        pending.delete('analytics');
      }
    }
    if (pending.size === 0) {
      return;
    }
    expect(Date.now() < deadline, `not reached within ${timeoutMs / 1000} s: ${[...pending].join(', ')}`);
    await sleep(250);
  }
}

/** Checks a body has exactly the schema's fields. */
function expectFields(body: Record<string, unknown>, fields: readonly string[], schema: string): void {
  expectEqual(Object.keys(body).sort().join(','), [...fields].sort().join(','), `${schema} fields`);
}

/** The entries of one kind. */
function count(entries: NotificationEntry[], kind: NotificationEntry['kind']): number {
  return entries.filter((e) => e.kind === kind).length;
}

/** The nearest-rank percentile of `values`. */
function percentile(values: readonly number[], p: number): number {
  const sorted = [...values].sort((a, b) => a - b);
  return sorted[Math.max(Math.ceil((p / 100) * sorted.length) - 1, 0)] ?? 0;
}

/** Whether a TCP connection to `host:port` opens within `timeoutMs`. */
function tcpConnects(host: string, port: number, timeoutMs: number): Promise<boolean> {
  return new Promise((resolve) => {
    const socket = connect({ host, port });
    const done = (connected: boolean) => {
      socket.destroy();
      resolve(connected);
    };
    socket.setTimeout(timeoutMs, () => done(false));
    socket.once('connect', () => done(true));
    socket.once('error', () => done(false));
  });
}

/** An IPv4 address as a number, for range checks. */
function ipv4(address: string): number {
  return address.split('.').reduce((value, octet) => value * 256 + Number(octet), 0);
}
