// Each service's database user reaches only its own database (FR-003).
import { readFile } from 'node:fs/promises';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { register } from '../registry.ts';
import { expect } from '../assert.ts';

const run = promisify(execFile);
const SECRETS_DIR = process.env.SECRETS_DIR ?? '/run/secrets/teampulse';

function psql(user: string, database: string, password: string) {
  return run('psql', ['-h', 'postgres', '-U', user, '-d', database, '-tAc', 'select 1'], {
    env: { ...process.env, PGPASSWORD: password, PGCONNECT_TIMEOUT: '5' },
  });
}

register('db-isolation', async (ctx) => {
  const password = (await readFile(`${SECRETS_DIR}/habit_db_password`, 'utf8')).trim();

  await ctx.step('habit_svc can connect to the habit database', async () => {
    const { stdout } = await psql('habit_svc', 'habit', password);
    expect(stdout.trim() === '1', `unexpected output: ${stdout.trim()}`);
  });

  await ctx.step('habit_svc is refused by the identity database with "permission denied"', async () => {
    try {
      await psql('habit_svc', 'identity', password);
    } catch (error) {
      const stderr = String((error as { stderr?: string }).stderr ?? '');
      expect(stderr.includes('permission denied'), `unexpected error: ${stderr.trim()}`);
      return;
    }
    throw new Error('habit_svc connected to the identity database');
  });
});
