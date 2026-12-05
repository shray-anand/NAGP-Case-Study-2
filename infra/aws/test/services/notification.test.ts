// The Notification worker built alone (FR-018, FR-053, D26, D27, data-model.md sections 6, 8 and 13, T033).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { NotificationService } from '../../src/services/notification/notification-service.ts';
import { TEST_ACCOUNT } from '../helpers.ts';
import {
  BASE_ENVIRONMENT, REGION, assertDeployment, assertEnvironment, assertExecutionRole, assertSecrets, buildAlone,
  declaredDependencies, scalingSignals, tableArn, taskGrants, type BuiltAlone,
} from './service-support.ts';

const queueArn = (name: string) => `arn:aws:sqs:${REGION}:${TEST_ACCOUNT}:${name}`;
const queueUrl = (name: string) => `https://sqs.${REGION}.amazonaws.com/${TEST_ACCOUNT}/${name}`;

let built: BuiltAlone;

before(() => {
  built = buildAlone('notification', (s) => {
    new NotificationService(s.stack, 'Notification', {
      runtime: s.runtime('notification'),
      queue: s.queue('notification'),
      deadLetterQueue: s.queue('notification-dlq'),
      remindersTable: s.table('notification-reminders'),
    });
  });
});

describe('Notification alone', () => {
  it('deploys one ARM64 task of the shared shape', () => assertDeployment(built, 'notification'));

  it('has the environment of section 6.1, entries to CloudWatch Logs', () => {
    const env = Object.fromEntries((built.container.Environment as { Name: string; Value: unknown }[]).map((e) => [e.Name, e.Value]));
    assert.match(JSON.stringify(env.Queue__Url), /notification"?/);
    assertEnvironment(built, {
      ...BASE_ENVIRONMENT,
      Queue__Url: env.Queue__Url,
      Queue__DeadLetterUrl: env.Queue__DeadLetterUrl,
      Reminders__TableName: 'notification-reminders',
      NotificationLog__Target: 'cloudwatch',
      NotificationLog__LogGroupName: env.NotificationLog__LogGroupName,
    });
    // The name, through a Ref to the entry log group, so the group exists before the worker writes.
    const groupId = (env.NotificationLog__LogGroupName as { Ref: string }).Ref;
    const group = built.template.toJSON().Resources[groupId] as { Type: string; Properties: { LogGroupName: string } };
    assert.equal(group.Type, 'AWS::Logs::LogGroup');
    assert.equal(group.Properties.LogGroupName, '/teampulse/notifications');
    for (const [key, name] of [['Queue__Url', 'notification'], ['Queue__DeadLetterUrl', 'notification-dlq']] as const) {
      const value = JSON.stringify(env[key]);
      assert.ok(value === JSON.stringify(queueUrl(name)) || (value.includes(`/${TEST_ACCOUNT}/${name}`) && value.includes('sqs.')), `${key}: ${value}`);
    }
  });

  it('has no secrets (section 6.2)', () => {
    assertSecrets(built, {});
    assertExecutionRole(built, 'notification', []);
  });

  it('has exactly the grants of section 8', () => {
    const grants = taskGrants(built);
    assert.equal(grants.length, 4);
    assert.ok(grants.includes(`sqs:ChangeMessageVisibility,sqs:DeleteMessage,sqs:ReceiveMessage -> ${queueArn('notification')}`), grants.join('\n'));
    assert.ok(grants.includes(`sqs:SendMessage -> ${queueArn('notification-dlq')}`), grants.join('\n'));
    assert.ok(
      grants.includes(`dynamodb:DeleteItem,dynamodb:GetItem,dynamodb:PutItem,dynamodb:Query,dynamodb:UpdateItem -> ${tableArn('notification-reminders')}`),
      grants.join('\n'),
    );
    assert.ok(grants.some((g) => g.startsWith('logs:CreateLogStream,logs:PutLogEvents -> ') && g.includes('NotificationLog')), grants.join('\n'));
  });

  it('has no target group or listener rule and scales on CPU only', () => {
    built.template.resourceCountIs('AWS::ElasticLoadBalancingV2::TargetGroup', 0);
    built.template.resourceCountIs('AWS::ElasticLoadBalancingV2::ListenerRule', 0);
    assert.deepEqual(built.service.LoadBalancers ?? [], []);
    assert.equal(built.service.HealthCheckGracePeriodSeconds, undefined);
    assert.deepEqual(scalingSignals(built), ['ECSServiceAverageCPUUtilization']);
  });

  it('creates the entry log group /teampulse/notifications, kept 7 days (D27)', () => {
    built.template.hasResourceProperties('AWS::Logs::LogGroup', { LogGroupName: '/teampulse/notifications', RetentionInDays: 7 });
  });

  it('takes only NotificationDependencies (section 13)', () => {
    assert.deepEqual(declaredDependencies('notification', 'notification-service.ts'), {
      interfaceName: 'NotificationDependencies',
      keys: ['deadLetterQueue', 'queue', 'remindersTable', 'runtime'],
      constructorType: 'NotificationDependencies',
    });
  });
});
