// The event platform: the scheduled rules on the default bus and the notification queue's policy
// (FR-027 to FR-029, D28, data-model.md sections 1 and 9, slice 8 R10, T062).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { readRouting, readSchedules } from '../../src/config/shared-files.ts';
import { resourcesOf, synthApp } from '../helpers.ts';

/** The template of the routed-event shape slice 8's worker reads (slice 8 research R10). */
const MESSAGE_TEMPLATE = JSON.stringify({
  version: '0',
  id: '<id>',
  'detail-type': 'ReminderDue',
  source: 'teampulse.scheduler',
  account: '<account>',
  time: '<time>',
  region: '<region>',
  resources: [],
  detail: { eventId: '<id>', schemaVersion: 1, occurredAt: '<time>', correlationId: '<id>', data: { scheduledAt: '<time>' } },
}).replace(/"(<[a-z]+>)"/g, '$1');

/** The rules without an event bus (the default bus) that run on a schedule. */
function scheduledRules(eventing: Template) {
  return resourcesOf(eventing, 'AWS::Events::Rule').filter(([, r]) => r.Properties!.ScheduleExpression !== undefined);
}

describe('event platform', () => {
  const eventing = synthApp().templates.eventing;
  const queueId = resourcesOf(eventing, 'AWS::SQS::Queue').find(([, q]) => q.Properties!.QueueName === 'notification')![0];

  it('creates one scheduled rule per schedules.json entry, on the default bus, to the queue', () => {
    const schedules = readSchedules();
    const rules = scheduledRules(eventing);
    assert.equal(rules.length, schedules.length);
    for (const schedule of schedules) {
      const [, rule] = rules.find(([, r]) => r.Properties!.Name === schedule.name)!;
      const p = rule.Properties!;
      assert.equal(p.EventBusName, undefined, 'scheduled rules live on the default bus');
      assert.equal(p.ScheduleExpression, schedule.expression);
      const targets = p.Targets as { Arn: unknown; InputTransformer: { InputPathsMap: Record<string, string>; InputTemplate: string } }[];
      assert.equal(targets.length, 1);
      assert.deepEqual(targets[0]!.Arn, { 'Fn::GetAtt': [queueId, 'Arn'] });
      assert.deepEqual(targets[0]!.InputTransformer.InputPathsMap, { id: '$.id', time: '$.time', account: '$.account', region: '$.region' });
      assert.equal(targets[0]!.InputTransformer.InputTemplate, MESSAGE_TEMPLATE);
    }
  });

  it('takes a schedule:<name> override (data-model.md section 1)', () => {
    const overridden = synthApp({ 'schedule:reminder-due-daily': 'cron(30 6 * * ? *)' }).templates.eventing;
    const [, rule] = scheduledRules(overridden)[0]!;
    assert.equal(rule.Properties!.ScheduleExpression, 'cron(30 6 * * ? *)');
  });

  it('admits EventBridge to the queue only for the eight notification rules and the schedules', () => {
    const allowedRules = new Set(
      resourcesOf(eventing, 'AWS::Events::Rule')
        .filter(([, r]) => (r.Properties!.Targets as { Arn: unknown }[]).some((t) => JSON.stringify(t.Arn) === JSON.stringify({ 'Fn::GetAtt': [queueId, 'Arn'] })))
        .map(([id]) => id),
    );
    const expectedCount = readRouting().filter((r) => r.targets.some((t) => t.type === 'sqs')).length + readSchedules().length;
    assert.equal(allowedRules.size, expectedCount);
    assert.equal(readRouting().filter((r) => r.name.endsWith('-to-notification')).length, 8);

    const policies = resourcesOf(eventing, 'AWS::SQS::QueuePolicy').filter(([, p]) => JSON.stringify(p.Properties!.Queues) === JSON.stringify([{ Ref: queueId }]));
    assert.equal(policies.length, 1);
    const statements = (policies[0]![1].Properties!.PolicyDocument as { Statement: Record<string, unknown>[] }).Statement;
    const sources = new Set<string>();
    for (const statement of statements) {
      assert.equal(statement.Effect, 'Allow');
      assert.deepEqual(statement.Principal, { Service: 'events.amazonaws.com' });
      assert.ok([statement.Action].flat().includes('sqs:SendMessage'));
      const source = (statement.Condition as { ArnEquals: { 'aws:SourceArn': { 'Fn::GetAtt': [string, string] } } }).ArnEquals['aws:SourceArn'];
      sources.add(source['Fn::GetAtt'][0]);
    }
    assert.deepEqual([...sources].sort(), [...allowedRules].sort());
  });

  it('declares the queues of data-model.md section 9', () => {
    const queues = Object.fromEntries(resourcesOf(eventing, 'AWS::SQS::Queue').map(([id, q]) => [q.Properties!.QueueName as string, { id, p: q.Properties! }]));
    const notification = queues['notification']!.p;
    assert.equal(notification.VisibilityTimeout, 60);
    assert.equal(notification.ReceiveMessageWaitTimeSeconds, 20);
    assert.equal(notification.MessageRetentionPeriod, 4 * 86400);
    assert.equal(notification.SqsManagedSseEnabled, true);
    assert.deepEqual(notification.RedrivePolicy, { deadLetterTargetArn: { 'Fn::GetAtt': [queues['notification-dlq']!.id, 'Arn'] }, maxReceiveCount: 5 });
    for (const name of ['notification-dlq', 'streak-processor-dlq', 'challenge-processor-dlq', 'analytics-aggregator-dlq']) {
      assert.equal(queues[name]!.p.MessageRetentionPeriod, 14 * 86400, name);
      assert.equal(queues[name]!.p.SqsManagedSseEnabled, true, name);
    }
    assert.equal(Object.keys(queues).length, 5);
  });
});
