// The three Lambda consumers, each built alone (FR-025, FR-053, D9, D14, D22, data-model.md sections 7,
// 8 and 13, R10, T061).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, it } from 'node:test';
import { Template } from 'aws-cdk-lib/assertions';
import ts from 'typescript';
import { ChallengeProcessor } from '../../src/services/challenge/challenge-processor.ts';
import { AnalyticsAggregator } from '../../src/services/insight/analytics-aggregator.ts';
import { StreakProcessor } from '../../src/services/tracking/streak-processor.ts';
import { WORKSPACE, resourcesOf, standInStack, statementsOfRole, type StandIn } from '../helpers.ts';
import { BUS_ARN, tableArn } from './service-support.ts';

const TABLE_ACTIONS = [
  'dynamodb:ConditionCheckItem',
  'dynamodb:DeleteItem',
  'dynamodb:GetItem',
  'dynamodb:PutItem',
  'dynamodb:Query',
  'dynamodb:UpdateItem',
].join(',');

/** One consumer's expectations (data-model.md sections 7 and 8). */
interface Case {
  readonly name: string;
  readonly file: string;
  readonly build: (s: StandIn) => void;
  readonly environment: Record<string, string>;
  readonly tables: string[];
  readonly publishes: boolean;
  readonly dependencies: string[];
}

const CASES: Case[] = [
  {
    name: 'streak-processor',
    file: 'tracking/streak-processor.ts',
    build: (s) => new StreakProcessor(s.stack, 'Consumer', { bus: s.bus, streaksTable: s.table('tracking-streaks') }, 'nodejs26.x'),
    environment: { EVENT_BUS_NAME: 'teampulse', STREAK_PROCESSOR_TABLE_NAME: 'tracking-streaks' },
    tables: ['tracking-streaks'],
    publishes: true,
    dependencies: ['bus', 'streaksTable'],
  },
  {
    name: 'challenge-processor',
    file: 'challenge/challenge-processor.ts',
    build: (s) => new ChallengeProcessor(s.stack, 'Consumer', { bus: s.bus, progressTable: s.table('challenge-progress') }, 'nodejs26.x'),
    environment: { EVENT_BUS_NAME: 'teampulse', CHALLENGE_PROCESSOR_TABLE_NAME: 'challenge-progress' },
    tables: ['challenge-progress'],
    publishes: true,
    dependencies: ['bus', 'progressTable'],
  },
  {
    name: 'analytics-aggregator',
    file: 'insight/analytics-aggregator.ts',
    build: (s) =>
      new AnalyticsAggregator(
        s.stack,
        'Consumer',
        { busName: 'teampulse', userDailyTable: s.table('insight-user-daily'), teamDailyTable: s.table('insight-team-daily') },
        'nodejs26.x',
      ),
    environment: {
      EVENT_BUS_NAME: 'teampulse',
      ANALYTICS_AGGREGATOR_TABLE_NAME: 'insight-user-daily',
      ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME: 'insight-team-daily',
    },
    tables: ['insight-team-daily', 'insight-user-daily'],
    publishes: false,
    dependencies: ['busName', 'teamDailyTable', 'userDailyTable'],
  },
];

/** The property names of the exported `*Dependencies` interface in a Lambda's file (FR-053). */
function dependencyKeys(file: string): string[] {
  const source = ts.createSourceFile(file, readFileSync(join(WORKSPACE, 'src/services', file), 'utf8'), ts.ScriptTarget.Latest, true);
  const declarations = source.statements.filter(ts.isInterfaceDeclaration).filter((d) => d.name.text.endsWith('Dependencies'));
  assert.equal(declarations.length, 1);
  return declarations[0]!.members.filter(ts.isPropertySignature).map((m) => m.name.getText(source)).sort();
}

for (const c of CASES) {
  describe(`${c.name} alone`, () => {
    const standIn = standInStack();
    c.build(standIn);
    const template = Template.fromStack(standIn.stack);
    const functions = resourcesOf(template, 'AWS::Lambda::Function').filter(([, f]) => f.Properties!.FunctionName === c.name);
    assert.equal(functions.length, 1);
    const fn = functions[0]![1].Properties!;

    it('runs nodejs26.x on ARM64 with 256 MB and 30 s, outside the VPC (D14)', () => {
      assert.equal(fn.Runtime, 'nodejs26.x');
      assert.deepEqual(fn.Architectures, ['arm64']);
      assert.equal(fn.MemorySize, 256);
      assert.equal(fn.Timeout, 30);
      assert.equal(fn.VpcConfig, undefined);
      assert.equal(fn.ReservedConcurrentExecutions, undefined);
    });

    it('retries twice over six hours, then its own dead-letter queue (D22)', () => {
      template.hasResourceProperties('AWS::Lambda::EventInvokeConfig', { MaximumRetryAttempts: 2, MaximumEventAgeInSeconds: 21600 });
      const queues = resourcesOf(template, 'AWS::SQS::Queue');
      assert.equal(queues.length, 1);
      const [queueId, queue] = queues[0]!;
      assert.equal(queue.Properties!.QueueName, `${c.name}-dlq`);
      assert.equal(queue.Properties!.MessageRetentionPeriod, 14 * 24 * 3600);
      assert.equal(queue.Properties!.SqsManagedSseEnabled, true);
      assert.deepEqual(fn.DeadLetterConfig, { TargetArn: { 'Fn::GetAtt': [queueId, 'Arn'] } });
    });

    it('has the environment of section 7', () => {
      const env = (fn.Environment as { Variables: Record<string, unknown> }).Variables;
      const setting = `${c.name.toUpperCase().replaceAll('-', '_')}_DEAD_LETTER_QUEUE_URL`;
      const [queueId] = resourcesOf(template, 'AWS::SQS::Queue')[0]!;
      assert.deepEqual(env, { ...c.environment, [setting]: { Ref: queueId }, NODE_OPTIONS: '--enable-source-maps' });
    });

    it('logs to /aws/lambda/<function> for 7 days', () => {
      template.hasResourceProperties('AWS::Logs::LogGroup', { LogGroupName: `/aws/lambda/${c.name}`, RetentionInDays: 7 });
      assert.ok(fn.LoggingConfig);
    });

    it('has exactly the grants of section 8', () => {
      const roleId = (fn.Role as { 'Fn::GetAtt': [string, string] })['Fn::GetAtt'][0];
      const role = template.toJSON().Resources[roleId] as { Properties: { ManagedPolicyArns?: unknown } };
      assert.equal(role.Properties.ManagedPolicyArns, undefined);
      const [logGroupId] = resourcesOf(template, 'AWS::Logs::LogGroup').find(([, g]) => g.Properties!.LogGroupName === `/aws/lambda/${c.name}`)!;
      const [queueId] = resourcesOf(template, 'AWS::SQS::Queue')[0]!;
      const lines = statementsOfRole(template, roleId)
        .map((s) => `${[s.Action].flat().sort().join(',')} -> ${JSON.stringify([s.Resource].flat())}`)
        .sort();
      const expected = [
        `logs:CreateLogStream,logs:PutLogEvents -> ${JSON.stringify([{ 'Fn::GetAtt': [logGroupId, 'Arn'] }])}`,
        `${TABLE_ACTIONS} -> ${JSON.stringify(c.tables.map(tableArn).sort())}`,
        `sqs:SendMessage -> ${JSON.stringify([{ 'Fn::GetAtt': [queueId, 'Arn'] }])}`,
        ...(c.publishes ? [`events:PutEvents -> ${JSON.stringify([BUS_ARN])}`] : []),
      ].sort();
      // Table resources come sorted from c.tables; normalize the synthesized order the same way.
      const normalized = lines.map((l) => (l.startsWith('dynamodb:') ? `${l.split(' -> ')[0]} -> ${JSON.stringify((JSON.parse(l.split(' -> ')[1]!) as string[]).sort())}` : l));
      assert.deepEqual(normalized.sort(), expected);
    });

    it('takes only its section 13 dependencies', () => {
      assert.deepEqual(dependencyKeys(c.file), c.dependencies);
    });
  });
}
