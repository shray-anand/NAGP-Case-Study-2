// Local table bootstrap (specs/004-event-pipeline-streaks tasks T008, research R10).
import assert from 'node:assert/strict';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterEach, beforeEach, describe, it } from 'node:test';
import { ensureTables, readTablesFile, type TableClient } from '../src/local-tables.ts';
import { setLogSink } from '../src/log.ts';

const shippedTables = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'dynamodb', 'tables.json');

beforeEach(() => setLogSink(() => {}));
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const error = (name: string) => Object.assign(new Error(name), { name });

class FakeTables implements TableClient {
  readonly existing = new Set<string>();
  readonly ttlEnabled = new Set<string>();
  readonly sent: Array<{ name: string; input: Record<string, unknown> }> = [];
  unreachableFor = 0;
  ttlFailuresLeft = 0;

  async send(command: object): Promise<unknown> {
    const { name } = command.constructor;
    const input = (command as { input: Record<string, unknown> }).input;
    const table = input.TableName as string;
    this.sent.push({ name, input });
    if (this.unreachableFor > 0) {
      this.unreachableFor--;
      throw error('NetworkingError');
    }
    if (name === 'DescribeTableCommand') {
      if (!this.existing.has(table)) {
        throw error('ResourceNotFoundException');
      }
      return {};
    }
    if (name === 'CreateTableCommand') {
      this.existing.add(table);
    }
    if (name === 'DescribeTimeToLiveCommand') {
      return { TimeToLiveDescription: { TimeToLiveStatus: this.ttlEnabled.has(table) ? 'ENABLED' : 'DISABLED' } };
    }
    if (name === 'UpdateTimeToLiveCommand') {
      if (this.ttlFailuresLeft > 0) {
        this.ttlFailuresLeft--;
        throw error('InternalServerError');
      }
      this.ttlEnabled.add(table);
    }
    return {};
  }
}

describe('ensureTables', () => {
  it('reads tracking-streaks from the shipped file', () => {
    const tables = readTablesFile(shippedTables);
    assert.equal(tables.length, 1);
    assert.equal(tables[0]!.TableName, 'tracking-streaks');
    assert.equal(tables[0]!.timeToLiveAttribute, 'expiresAt');
  });

  it('creates a missing table without the TTL key in its input, then turns TTL on', async () => {
    const client = new FakeTables();
    const created = await ensureTables(client, readTablesFile(shippedTables));
    assert.deepEqual(created, ['tracking-streaks']);
    const create = client.sent.find((s) => s.name === 'CreateTableCommand')!;
    assert.equal('timeToLiveAttribute' in create.input, false);
    const ttl = client.sent.find((s) => s.name === 'UpdateTimeToLiveCommand')!;
    assert.deepEqual(ttl.input.TimeToLiveSpecification, { AttributeName: 'expiresAt', Enabled: true });
  });

  it('leaves an existing table with TTL on alone', async () => {
    const client = new FakeTables();
    client.existing.add('tracking-streaks');
    client.ttlEnabled.add('tracking-streaks');
    const created = await ensureTables(client, readTablesFile(shippedTables));
    assert.deepEqual(created, []);
    assert.deepEqual(client.sent.map((s) => s.name), ['DescribeTableCommand', 'DescribeTimeToLiveCommand']);
  });

  it('turns TTL on for an existing table that has it off', async () => {
    const client = new FakeTables();
    client.existing.add('tracking-streaks');
    assert.deepEqual(await ensureTables(client, readTablesFile(shippedTables)), []);
    assert.ok(client.ttlEnabled.has('tracking-streaks'));
  });

  it('retries the TTL step when it fails right after CreateTable', async () => {
    const client = new FakeTables();
    client.ttlFailuresLeft = 1;
    const options = { retryDelayMs: 1, sleep: async () => {} };
    await ensureTables(client, readTablesFile(shippedTables), options);
    assert.ok(client.existing.has('tracking-streaks'));
    assert.ok(client.ttlEnabled.has('tracking-streaks'));
    assert.equal(client.sent.filter((s) => s.name === 'UpdateTimeToLiveCommand').length, 2);
  });

  it('retries while DynamoDB is unreachable, and gives up at the deadline', async () => {
    const client = new FakeTables();
    client.unreachableFor = 3;
    let clock = 0;
    const options = { retryDelayMs: 1000, deadlineMs: 60000, now: () => clock, sleep: async (ms: number) => void (clock += ms) };
    assert.deepEqual(await ensureTables(client, readTablesFile(shippedTables), options), ['tracking-streaks']);

    const down = new FakeTables();
    down.unreachableFor = 1000;
    clock = 0;
    await assert.rejects(ensureTables(down, readTablesFile(shippedTables), options), { name: 'NetworkingError' });
    assert.ok(clock >= 60000);
  });
});
