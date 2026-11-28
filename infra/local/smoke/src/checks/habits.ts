// The habits walkthrough through the gateway (specs/003-habits-activity-logging quickstart, research R15):
// create a private and a shared habit, log a day done then missed, complete the habit, check the
// teammate's view, and follow each step's event to the bus. No habit name may reach an event or a log.
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { HABITS_URL, TRACKING_URL, api, recentEvents, utcToday, waitForEvent } from '../habit-client.ts';
import { ADMIN_EMAIL, adminPassword, ensureSmokeTeam, registerSmokeUser, signIn, type SmokeUser } from '../identity-client.ts';
import { lokiCount } from '../loki.ts';

register('habits', async (ctx) => {
  const run = randomBytes(4).toString('hex');
  const correlation = (step: string) => `smoke-habits-${run}-${step}`;
  const privateName = `smoke-habit-${randomBytes(6).toString('hex')}`;
  const sharedName = `smoke-habit-${randomBytes(6).toString('hex')}`;
  const today = utcToday();
  let owner: SmokeUser | undefined;
  let teammate: SmokeUser | undefined;
  let privateId = '';
  let sharedId = '';

  await ctx.step('two members of the smoke team register', async () => {
    const teamId = await ensureSmokeTeam(await signIn(ADMIN_EMAIL, await adminPassword()));
    owner = await registerSmokeUser(teamId);
    teammate = await registerSmokeUser(teamId);
  });
  if (!owner || !teammate) {
    return;
  }
  const ownerToken = owner.token;
  const teammateToken = teammate.token;

  await ctx.step('the owner creates a private and a team-shared habit (201)', async () => {
    const created = await api('POST', HABITS_URL, {
      token: ownerToken,
      body: { name: privateName, activityType: 'hydration' },
      correlationId: correlation('create-private'),
    });
    expectEqual(created.status, 201, 'private habit status');
    privateId = ((await created.json()) as { id: string }).id;

    const shared = await api('POST', HABITS_URL, {
      token: ownerToken,
      body: { name: sharedName, activityType: 'exercise', visibility: 'team-shared' },
      correlationId: correlation('create-shared'),
    });
    expectEqual(shared.status, 201, 'shared habit status');
    sharedId = ((await shared.json()) as { id: string }).id;
  });

  await ctx.step('HabitCreated reaches the bus within 10 s, with IDs and categories only', async () => {
    const event = await waitForEvent(correlation('create-private'), 'HabitCreated');
    expectEqual(event.source, 'teampulse.habit', 'source');
    expectEqual(event.detail.data.habitId, privateId, 'habitId');
    expectEqual(event.detail.data.userId, owner!.userId, 'userId');
    expectEqual(Object.keys(event.detail.data).sort().join(','), 'activityType,habitId,teamId,userId,visibility', 'data fields');
  });

  const entryUrl = `${TRACKING_URL}/habits/${sharedId}/entries/${today}`;

  await ctx.step('the owner logs today as done (201), and ActivityLogged arrives with previousStatus null', async () => {
    const response = await api('PUT', entryUrl, { token: ownerToken, body: { status: 'done' }, correlationId: correlation('log-done') });
    expectEqual(response.status, 201, 'status');
    const event = await waitForEvent(correlation('log-done'), 'ActivityLogged');
    expectEqual(event.source, 'teampulse.tracking', 'source');
    expectEqual(event.detail.data.status, 'done', 'status');
    expectEqual(event.detail.data.previousStatus, null, 'previousStatus');
    expectEqual(event.detail.data.activityType, 'exercise', 'activityType from Habit');
  });

  await ctx.step('the owner changes today to missed (200), and ActivityLogged carries previousStatus "done"', async () => {
    const response = await api('PUT', entryUrl, { token: ownerToken, body: { status: 'missed' }, correlationId: correlation('log-missed') });
    expectEqual(response.status, 200, 'status');
    const event = await waitForEvent(correlation('log-missed'), 'ActivityLogged');
    expectEqual(event.detail.data.previousStatus, 'done', 'previousStatus');
    expectEqual(event.detail.data.status, 'missed', 'status');
  });

  await ctx.step('the owner completes the habit (200), and HabitCompleted reaches the bus', async () => {
    const response = await api('PUT', `${HABITS_URL}/${sharedId}/status`, {
      token: ownerToken,
      body: { status: 'completed' },
      correlationId: correlation('complete'),
    });
    expectEqual(response.status, 200, 'status');
    expectEqual(((await response.json()) as { status: string }).status, 'completed', 'habit status');
    await waitForEvent(correlation('complete'), 'HabitCompleted');
  });

  await ctx.step('a completed habit refuses new entries with 409', async () => {
    const response = await api('PUT', entryUrl, { token: ownerToken, body: { status: 'done' } });
    expectEqual(response.status, 409, 'status');
  });

  await ctx.step('the teammate sees only the shared habit, with no owner field', async () => {
    const response = await api('GET', `${HABITS_URL}/team?pageSize=100`, { token: teammateToken });
    expectEqual(response.status, 200, 'status');
    const items = ((await response.json()) as { items: Array<Record<string, unknown>> }).items;
    const shared = items.find((h) => h.id === sharedId);
    expect(shared, 'the shared habit is not in the team list');
    expect(!items.some((h) => h.id === privateId), 'the private habit is in the team list');
    expectEqual(Object.keys(shared).sort().join(','), 'activityType,description,id,name,status', 'team habit fields');
    expectEqual((await api('GET', `${HABITS_URL}/${privateId}`, { token: teammateToken })).status, 404, 'private habit read status');
  });

  await ctx.step('the teammate gets 403 logging the shared habit (the owner token stays with Habit)', async () => {
    const response = await api('PUT', entryUrl, { token: teammateToken, body: { status: 'done' } });
    expectEqual(response.status, 403, 'status');
  });

  await ctx.step('no event on the bus holds either habit name', async () => {
    const steps = ['create-private', 'create-shared', 'log-done', 'log-missed', 'complete'];
    for (const step of steps) {
      const text = JSON.stringify(await recentEvents(correlation(step)));
      expect(!text.includes(privateName) && !text.includes(sharedName), `an event of step ${step} holds a habit name`);
    }
  });

  await ctx.step("Loki has neither habit name nor either member's token", async () => {
    // Wait until this run's own entries have arrived, so an empty answer means something.
    const deadline = Date.now() + 15_000;
    while ((await lokiCount(sharedId)) === 0) {
      expect(Date.now() < deadline, `no log entry for this run's habit (${sharedId}) reached Loki within 15 s`);
      await sleep(1000);
    }
    for (const value of [privateName, sharedName, ownerToken, teammateToken]) {
      expectEqual(await lokiCount(value), 0, 'Loki entries containing a habit name or a token');
    }
  });
});
