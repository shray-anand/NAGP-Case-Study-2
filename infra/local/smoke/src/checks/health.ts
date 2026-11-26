// Every component in data-model.md section 11 answers its health signal. Retries for up to 180 s.
import { access } from 'node:fs/promises';
import { execFile } from 'node:child_process';
import { promisify } from 'node:util';
import { register } from '../registry.ts';
import { GATEWAY_URL, expect, get, sleep } from '../assert.ts';

const run = promisify(execFile);
const DEADLINE_MS = Number(process.env.SMOKE_HEALTH_TIMEOUT_MS ?? 180_000);

type Probe = () => Promise<void>;

function http(url: string, accept: (status: number) => boolean = (status) => status === 200): Probe {
  return async () => {
    const response = await get(url, {}, 3000);
    await response.arrayBuffer();
    expect(accept(response.status), `HTTP ${response.status} from ${url}`);
  };
}

const probes: Record<string, Probe> = {
  identity: http('http://identity:8080/health'),
  habit: http('http://habit:8080/health'),
  tracking: http('http://tracking:8080/health'),
  challenge: http('http://challenge:8080/health'),
  insight: http('http://insight:8080/health'),
  notification: http('http://notification:8080/health'),
  gateway: http(`${GATEWAY_URL}/healthz`),
  'event-dispatcher': http('http://event-dispatcher:8080/health'),
  postgres: async () => {
    await run('pg_isready', ['-h', 'postgres', '-p', '5432', '-t', '3']);
  },
  // Any HTTP response means DynamoDB Local is serving: it answers a bare GET with 400.
  'dynamodb-local': http('http://dynamodb-local:8000/', (status) => status >= 200 && status < 500),
  elasticmq: http('http://elasticmq:9324/?Action=ListQueues'),
  'otel-collector': http('http://otel-collector:13133/'),
  jaeger: http('http://jaeger:16686/'),
  loki: http('http://loki:3100/ready'),
  grafana: http('http://grafana:3000/api/health'),
  // secrets-init has no network endpoint. The files it distributes are its signal.
  'secrets-init': async () => {
    await access('/run/secrets/teampulse/habit_db_password');
  },
};

async function waitFor(probe: Probe): Promise<void> {
  const deadline = Date.now() + DEADLINE_MS;
  for (;;) {
    try {
      await probe();
      return;
    } catch (error) {
      if (Date.now() >= deadline) {
        throw error;
      }
      await sleep(2000);
    }
  }
}

register('health', async (ctx) => {
  const names = Object.keys(probes);
  const results = await Promise.allSettled(Object.values(probes).map(waitFor));
  for (const [i, result] of results.entries()) {
    await ctx.step(`${names[i]} is healthy`, () => {
      if (result.status === 'rejected') {
        throw result.reason;
      }
    });
  }
});
