// The shared-file readers (FR-026, FR-029, D33, T010): the same files and checks as the dispatcher,
// and queue values equal to elasticmq.conf.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, it } from 'node:test';
import {
  parseRouting,
  QUEUE_SETTINGS,
  readRouting,
  readSchedules,
  readTables,
  REPOSITORY_ROOT,
  SharedFileError,
} from '../src/config/shared-files.ts';

describe('shared files', () => {
  it('reads 16 routing rules with unique names and known targets', () => {
    const rules = readRouting();
    assert.equal(rules.length, 16);
    assert.equal(new Set(rules.map((r) => r.name)).size, 16);
  });

  it('rejects a duplicate rule name and an unknown target', () => {
    const rule = { name: 'a', source: 'teampulse.x', detailType: 'X', targets: [{ type: 'sqs', queue: 'notification' }] };
    assert.throws(() => parseRouting({ rules: [rule, rule] }), (e: Error) => e instanceof SharedFileError && /duplicate rule name "a"/.test(e.message));
    assert.throws(() => parseRouting({ rules: [{ ...rule, targets: [{ type: 'lambda', function: 'nope' }] }] }), /unknown function "nope"/);
    assert.throws(() => parseRouting({ rules: [{ ...rule, targets: [{ type: 'sqs', queue: 'other' }] }] }), /unknown queue "other"/);
  });

  it('reads the reminder-due-daily schedule', () => {
    assert.deepEqual(readSchedules().map((s) => s.name), ['reminder-due-daily']);
  });

  it('reads the five tables of data-model.md section 9', () => {
    assert.deepEqual(readTables().map((t) => t.TableName).sort(), [
      'challenge-progress', 'insight-team-daily', 'insight-user-daily', 'notification-reminders', 'tracking-streaks',
    ]);
  });

  it('has the queue values of elasticmq.conf', () => {
    const conf = readFileSync(join(REPOSITORY_ROOT, 'infra/local/elasticmq/elasticmq.conf'), 'utf8');
    const block = conf.slice(conf.indexOf('queues {'));
    const declared = [...block.matchAll(/^  ([a-z-]+) \{([\s\S]*?)^  \}/gm)].map(([, name, body]) => ({
      name: name!,
      visibility: Number(/defaultVisibilityTimeout = (\d+) seconds/.exec(body!)![1]),
      wait: Number(/receiveMessageWait = (\d+) seconds/.exec(body!)![1]),
      deadLetter: /name = "([a-z-]+)"\s+maxReceiveCount = (\d+)/.exec(body!),
    }));
    assert.deepEqual(declared.map((q) => q.name).sort(), Object.keys(QUEUE_SETTINGS).sort());
    for (const queue of declared) {
      const settings = QUEUE_SETTINGS[queue.name]!;
      assert.equal(settings.visibilityTimeoutSeconds, queue.visibility, queue.name);
      assert.equal(settings.receiveWaitSeconds, queue.wait, queue.name);
      assert.deepEqual(
        settings.deadLetter,
        queue.deadLetter === null ? undefined : { queue: queue.deadLetter[1], maxReceiveCount: Number(queue.deadLetter[2]) },
        queue.name,
      );
    }
  });
});
