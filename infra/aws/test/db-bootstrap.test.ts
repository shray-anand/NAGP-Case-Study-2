// The database bootstrap script against a real PostgreSQL 18.6 (D31, R7, FR-024, T027): idempotent,
// one database and login role per service, each role connecting only to its own database, a changed
// password applied, and no password in the output. Needs Docker, as the other container tests do.
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { after, before, describe, it } from 'node:test';
import { GenericContainer, Wait, type StartedTestContainer } from 'testcontainers';
import { DATABASE_SERVICES } from '../src/config/names.ts';
import { REPOSITORY_ROOT } from '../src/config/shared-files.ts';
import { BOOTSTRAP_SCRIPT } from '../src/platform/data/database-bootstrap.ts';

const IMAGE = 'postgres:18.6-alpine3.24';
const MASTER = { user: 'teampulse_admin', password: randomBytes(12).toString('hex') };

let container: StartedTestContainer;

/** Runs a command in the container and returns its exit code and combined output. */
async function exec(command: string[], env: Record<string, string> = {}): Promise<{ exitCode: number; output: string }> {
  const result = await container.exec(command, { env });
  return { exitCode: result.exitCode, output: result.output };
}

/** Runs the bootstrap script as the RDS-like master over TCP, with the given service passwords. */
function bootstrap(passwords: Record<string, string>) {
  return exec(['sh', '/tmp/bootstrap.sh'], {
    PGHOST: '127.0.0.1',
    PGUSER: MASTER.user,
    PGPASSWORD: MASTER.password,
    PGSSLMODE: 'disable',
    ...Object.fromEntries(Object.entries(passwords).map(([service, password]) => [`${service.toUpperCase()}_DB_PASSWORD`, password])),
  });
}

/** Whether `role` can open `database` over TCP with `password` (pg_hba checks passwords on TCP). */
async function connects(role: string, password: string, database: string): Promise<boolean> {
  const result = await exec(['psql', '-h', '127.0.0.1', '-U', role, '-d', database, '-tAc', 'SELECT 1'], { PGPASSWORD: password, PGSSLMODE: 'disable' });
  return result.exitCode === 0;
}

/** A query run as the superuser over the local socket. */
async function query(sql: string): Promise<string> {
  const result = await exec(['psql', '-U', 'postgres', '-tAc', sql]);
  assert.equal(result.exitCode, 0, result.output);
  return result.output.trim();
}

const passwords = () => Object.fromEntries(DATABASE_SERVICES.map((s) => [s, randomBytes(16).toString('base64url')]));

describe('db-bootstrap script', { timeout: 180_000 }, () => {
  before(async () => {
    container = await new GenericContainer(IMAGE)
      .withEnvironment({ POSTGRES_PASSWORD: randomBytes(12).toString('hex') })
      .withCopyContentToContainer([{ content: readFileSync(join(REPOSITORY_ROOT, BOOTSTRAP_SCRIPT), 'utf8'), target: '/tmp/bootstrap.sh' }])
      .withWaitStrategy(Wait.forLogMessage(/database system is ready to accept connections/, 2))
      .start();
    // The image trusts loopback TCP; require passwords on every TCP connection, as RDS does.
    const hba = await exec(['sh', '-c', 'printf "local all all trust\\nhost all all all scram-sha-256\\n" > "$PGDATA/pg_hba.conf"']);
    assert.equal(hba.exitCode, 0, hba.output);
    await query('SELECT pg_reload_conf()');
    // As on RDS: the master may create roles and databases but isn't a superuser.
    await query(`CREATE ROLE ${MASTER.user} LOGIN CREATEROLE CREATEDB NOSUPERUSER PASSWORD '${MASTER.password}'`);
  });

  after(async () => {
    await container?.stop();
  });

  it('creates the four databases and roles, twice without error, and changes a password', async () => {
    const first = passwords();
    const outputs: string[] = [];
    for (let run = 0; run < 2; run++) {
      const result = await bootstrap(first);
      outputs.push(result.output);
      assert.equal(result.exitCode, 0, result.output);
    }
    for (const service of DATABASE_SERVICES) {
      assert.equal(await query(`SELECT count(*) FROM pg_database WHERE datname = '${service}'`), '1');
      assert.equal(await query(`SELECT pg_get_userbyid(datdba) FROM pg_database WHERE datname = '${service}'`), `${service}_svc`);
      assert.equal(await query(`SELECT rolcanlogin AND NOT rolsuper FROM pg_roles WHERE rolname = '${service}_svc'`), 't');
      for (const other of DATABASE_SERVICES) {
        assert.equal(await connects(`${service}_svc`, first[service]!, other), other === service, `${service}_svc on ${other}`);
      }
    }

    const second = { ...first, identity: randomBytes(16).toString('base64url') };
    const changed = await bootstrap(second);
    outputs.push(changed.output);
    assert.equal(changed.exitCode, 0, changed.output);
    assert.equal(await connects('identity_svc', second.identity!, 'identity'), true);
    assert.equal(await connects('identity_svc', first.identity!, 'identity'), false);

    for (const output of outputs) {
      for (const password of [...Object.values(first), ...Object.values(second), MASTER.password]) {
        assert.ok(!output.includes(password), 'a password appears in the output');
      }
    }
  });

  it('refuses to run without a service password', async () => {
    const { habit: _omitted, ...rest } = passwords();
    const result = await bootstrap(rest);
    assert.notEqual(result.exitCode, 0);
    assert.match(result.output, /HABIT_DB_PASSWORD is required/);
  });
});
