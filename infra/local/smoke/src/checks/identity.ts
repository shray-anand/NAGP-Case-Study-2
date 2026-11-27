// The walkthrough's identity steps through the gateway (specs/002-identity quickstart step 8):
// administrator sign-in, the generic failure, teams, registration, roles and the log privacy check.
import { randomBytes } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual, sleep } from '../assert.ts';
import { ADMIN_EMAIL, adminPassword, call, claims, signIn } from '../identity-client.ts';

register('identity', async (ctx) => {
  const password = await adminPassword();
  let adminToken = '';

  // ---- US1: sign in and out ---------------------------------------------------------------------

  await ctx.step('the initial administrator signs in and the session says role=admin', async () => {
    adminToken = await signIn(ADMIN_EMAIL, password);
    expectEqual(claims(adminToken).role, 'admin', 'role claim');
  });

  await ctx.step('GET /api/identity/me returns the administrator', async () => {
    const response = await call('GET', '/me', { token: adminToken });
    expectEqual(response.status, 200, 'status');
    const me = (await response.json()) as { email: string; role: string; displayName: string };
    expectEqual(me.email, ADMIN_EMAIL, 'email');
    expectEqual(me.role, 'admin', 'role');
    expectEqual(me.displayName, 'Administrator', 'displayName');
  });

  await ctx.step('a wrong password and an unknown email address get identical 401 bodies', async () => {
    const wrong = await call('POST', '/sessions', { body: { email: ADMIN_EMAIL, password: `${password}-wrong` } });
    const unknown = await call('POST', '/sessions', {
      body: { email: `nobody-${randomBytes(4).toString('hex')}@teampulse.local`, password: 'whatever-password' },
    });
    expectEqual(wrong.status, 401, 'wrong password status');
    expectEqual(unknown.status, 401, 'unknown email status');
    const strip = async (response: Response) => {
      const { correlationId: _c, traceId: _t, ...rest } = (await response.json()) as Record<string, unknown>;
      return JSON.stringify(rest);
    };
    expectEqual(await strip(wrong), await strip(unknown), 'bodies without correlationId and traceId');
    // A success clears the throttle row, so repeated runs never lock the administrator out.
    adminToken = await signIn(ADMIN_EMAIL, password);
  });

  // ---- US2: teams ---------------------------------------------------------------------------------

  let teamId = '';
  await ctx.step(`the "${SMOKE_TEAM}" team exists and anyone can find it in GET /teams`, async () => {
    const created = await call('POST', '/admin/teams', { token: adminToken, body: { name: SMOKE_TEAM } });
    expect(created.status === 201 || created.status === 409, `create team: expected 201 or 409, got ${created.status}`);
    const team = await findTeam('/teams');
    expect(team, `"${SMOKE_TEAM}" is not in GET /api/identity/teams`);
    expectEqual(Object.keys(team!).sort().join(','), 'id,name', 'public team fields');
    teamId = String(team!.id);
  });

  await ctx.step(`GET /admin/teams lists "${SMOKE_TEAM}" with its member count`, async () => {
    const team = await findTeam('/admin/teams', adminToken);
    expect(team, `"${SMOKE_TEAM}" is not in GET /api/identity/admin/teams`);
    expect(typeof team!.memberCount === 'number', 'memberCount is a number');
  });

  // ---- US3: registration ----------------------------------------------------------------------------

  const smokeEmail = `smoke-${randomBytes(6).toString('hex')}@teampulse.local`;
  const smokePassword = randomBytes(15).toString('base64url');
  let smokeUserId = '';
  const tokens: string[] = [adminToken];

  await ctx.step('a new user registers into the team and gets an employee session', async () => {
    const response = await call('POST', '/registrations', {
      body: { email: smokeEmail, displayName: 'Smoke Check', password: smokePassword, teamId },
    });
    expectEqual(response.status, 201, 'status');
    const token = ((await response.json()) as { accessToken: string }).accessToken;
    tokens.push(token);
    smokeUserId = claims(token).sub;
  });

  let userToken = '';
  await ctx.step('the new user signs in as an employee of the team', async () => {
    userToken = await signIn(smokeEmail, smokePassword);
    tokens.push(userToken);
    const c = claims(userToken);
    expectEqual(c.role, 'employee', 'role claim');
    expectEqual(c.team_id, teamId, 'team_id claim');
  });

  await ctx.step('the employee gets 403 from GET /admin/teams', async () => {
    expectEqual((await call('GET', '/admin/teams', { token: userToken })).status, 403, 'status');
  });

  // ---- US4: roles ---------------------------------------------------------------------------------------

  await ctx.step('the employee gets 403 from GET /admin/users', async () => {
    expectEqual((await call('GET', '/admin/users', { token: userToken })).status, 403, 'status');
  });

  await ctx.step('the administrator makes the user a manager of the team', async () => {
    const response = await call('PUT', `/admin/users/${smokeUserId}/role`, {
      token: adminToken,
      body: { role: 'manager', managedTeamId: teamId },
    });
    expectEqual(response.status, 200, 'status');
  });

  await ctx.step('at the next sign-in the session says role=manager with the managed team', async () => {
    const token = await signIn(smokeEmail, smokePassword);
    tokens.push(token);
    const c = claims(token);
    expectEqual(c.role, 'manager', 'role claim');
    expectEqual(c.managed_team_id, teamId, 'managed_team_id claim');
  });

  // ---- SC-007: nothing personal or secret reaches the logs -------------------------------------------

  await ctx.step("Loki has none of this run's email addresses, passwords or tokens", async () => {
    // Wait until this run's own entries have arrived, so an empty answer means something.
    const deadline = Date.now() + 15_000;
    while ((await lokiCount(smokeUserId)) === 0) {
      expect(Date.now() < deadline, `no log entry for this run's user (${smokeUserId}) reached Loki within 15 s`);
      await sleep(1000);
    }
    const sensitive = [smokeEmail, smokePassword, password, ...tokens, ...tokens.map((t) => t.split('.')[2]!)];
    for (const value of sensitive) {
      expectEqual(await lokiCount(value), 0, 'Loki entries containing a sensitive value');
    }
  });
});

const SMOKE_TEAM = 'Smoke Checks';

/** Finds the smoke team in every page of a team list. */
async function findTeam(path: string, token?: string): Promise<Record<string, unknown> | undefined> {
  for (let page = 1; ; page++) {
    const response = await call('GET', `${path}?page=${page}&pageSize=100`, { token });
    expectEqual(response.status, 200, `GET ${path} status`);
    const body = (await response.json()) as { items: Array<Record<string, unknown>>; total: number };
    const team = body.items.find((t) => t.name === SMOKE_TEAM);
    if (team || body.items.length === 0 || page * 100 >= body.total) {
      return team;
    }
  }
}

const LOKI_URL = process.env.LOKI_URL ?? 'http://loki:3100';

/** Log lines from any service in the last 10 minutes that contain `value`. */
async function lokiCount(value: string): Promise<number> {
  const end = BigInt(Date.now()) * 1_000_000n;
  const start = end - 10n * 60n * 1_000_000_000n;
  const query = `{service_name=~".+"} |= ${JSON.stringify(value)}`;
  const url = `${LOKI_URL}/loki/api/v1/query_range?${new URLSearchParams({
    query,
    start: String(start),
    end: String(end),
    limit: '100',
  })}`;
  const response = await fetch(url, { signal: AbortSignal.timeout(10_000) });
  expectEqual(response.status, 200, 'Loki query status');
  const body = (await response.json()) as { data: { result: Array<{ values: unknown[] }> } };
  return body.data.result.reduce((n, stream) => n + stream.values.length, 0);
}
