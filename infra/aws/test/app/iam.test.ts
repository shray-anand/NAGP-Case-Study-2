// Least privilege over the whole app (FR-031 to FR-033, data-model.md section 8, R11, T077): every
// role TeamPulse defines holds exactly the statements of section 8; the CDK's own handlers keep theirs,
// and the only `Resource: "*"` statements are R11's exceptions.
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp, type StackKey } from '../helpers.ts';

/** One expected statement: its actions, and a pattern its resources' JSON must match (each one). */
type Grant = readonly [actions: readonly string[], resource: RegExp];

const LOGS = ['logs:CreateLogStream', 'logs:PutLogEvents'];
const SECRET_READ = ['secretsmanager:DescribeSecret', 'secretsmanager:GetSecretValue'];
const TABLE_READ = ['dynamodb:GetItem', 'dynamodb:Query'];
const CONSUMER_TABLE = ['dynamodb:ConditionCheckItem', 'dynamodb:DeleteItem', 'dynamodb:GetItem', 'dynamodb:PutItem', 'dynamodb:Query', 'dynamodb:UpdateItem'];
const BUS = /EventBus[0-9A-F]{8}/;

/** A service's execution role: its repository, the token, its log group and its secrets. */
function executionRole(service: string, secrets: RegExp | undefined): Grant[] {
  const Service = service[0]!.toUpperCase() + service.slice(1);
  return [
    [['ecr:BatchCheckLayerAvailability', 'ecr:BatchGetImage', 'ecr:GetDownloadUrlForLayer'], new RegExp(`Repositories${service}[0-9A-F]{8}Arn`)],
    [['ecr:GetAuthorizationToken'], /^"\*"$/],
    [LOGS, new RegExp(`${Service}DeploymentLogs`)],
    ...(secrets ? [[SECRET_READ, secrets] as Grant] : []),
  ];
}

/** Section 8, by the role's logical ID prefix within its stack. */
const EXPECTED: Record<string, { stack: StackKey; grants: Grant[] }> = {
  IdentityPermissionsRolesExecutionRole: { stack: 'services', grants: executionRole('identity', /Secrets(identityDatabase|InitialAdmin)|SigningKeyPairPrivateKey/) },
  IdentityPermissionsRolesTaskRole: { stack: 'services', grants: [] },
  HabitPermissionsRolesExecutionRole: { stack: 'services', grants: executionRole('habit', /SecretshabitDatabase/) },
  HabitPermissionsRolesTaskRole: { stack: 'services', grants: [[['events:PutEvents'], BUS]] },
  TrackingPermissionsRolesExecutionRole: { stack: 'services', grants: executionRole('tracking', /SecretstrackingDatabase/) },
  TrackingPermissionsRolesTaskRole: { stack: 'services', grants: [[['events:PutEvents'], BUS], [TABLE_READ, /Tablestrackingstreaks/]] },
  ChallengePermissionsRolesExecutionRole: { stack: 'services', grants: executionRole('challenge', /SecretschallengeDatabase/) },
  ChallengePermissionsRolesTaskRole: { stack: 'services', grants: [[['events:PutEvents'], BUS], [TABLE_READ, /Tableschallengeprogress/]] },
  InsightPermissionsRolesExecutionRole: { stack: 'services', grants: executionRole('insight', undefined) },
  InsightPermissionsRolesTaskRole: { stack: 'services', grants: [[TABLE_READ, /Tablesinsight(user|team)daily/]] },
  NotificationPermissionsRolesExecutionRole: { stack: 'services', grants: executionRole('notification', undefined) },
  NotificationPermissionsRolesTaskRole: {
    stack: 'services',
    grants: [
      [['sqs:ChangeMessageVisibility', 'sqs:DeleteMessage', 'sqs:ReceiveMessage'], /NotificationQueuesQueue[0-9A-F]{8}Arn/],
      [['sqs:SendMessage'], /NotificationQueuesDeadLetterQue/],
      [['dynamodb:DeleteItem', 'dynamodb:GetItem', 'dynamodb:PutItem', 'dynamodb:Query', 'dynamodb:UpdateItem'], /Tablesnotificationreminders/],
      [LOGS, /NotificationNotificationLogEntries/],
    ],
  },
  StreakProcessorConsumerRole: {
    stack: 'eventing',
    grants: [[LOGS, /StreakProcessorConsumerLogs/], [CONSUMER_TABLE, /Tablestrackingstreaks/], [['events:PutEvents'], BUS], [['sqs:SendMessage'], /StreakProcessorConsumerDeadLetterQueue/]],
  },
  ChallengeProcessorConsumerRole: {
    stack: 'eventing',
    grants: [[LOGS, /ChallengeProcessorConsumerLogs/], [CONSUMER_TABLE, /Tableschallengeprogress/], [['events:PutEvents'], BUS], [['sqs:SendMessage'], /ChallengeProcessorConsumerDeadLetterQueue/]],
  },
  AnalyticsAggregatorConsumerRole: {
    stack: 'eventing',
    grants: [[LOGS, /AnalyticsAggregatorConsumerLogs/], [CONSUMER_TABLE, /Tablesinsight(user|team)daily/], [['sqs:SendMessage'], /AnalyticsAggregatorConsumerDeadLetterQueue/]],
  },
  DatabaseBootstrapExecutionRole: {
    stack: 'services',
    grants: [[LOGS, /DatabaseBootstrapLogs/], [SECRET_READ, /DatabaseInstanceSecret|Secrets(identity|habit|tracking|challenge)Database/]],
  },
  DatabaseBootstrapTaskRole: { stack: 'services', grants: [] },
  DatabaseBootstrapOnEventRole: {
    stack: 'services',
    grants: [[LOGS, /DatabaseBootstrapOnEventLogs/], [['ecs:RunTask'], /DatabaseBootstrapTaskDefinition/], [['iam:PassRole'], /DatabaseBootstrap(Execution|Task)Role/]],
  },
  DatabaseBootstrapIsCompleteRole: { stack: 'services', grants: [[LOGS, /DatabaseBootstrapIsCompleteLogs/], [['ecs:DescribeTasks'], /:task\/".*Cluster.*\/\*/]] },
  // D36: the CDK builds the proxy's image into its asset repository; the reads of the bucket are unsigned.
  SiteProxyRolesExecutionRole: {
    stack: 'frontend',
    grants: [
      [['ecr:BatchCheckLayerAvailability', 'ecr:BatchGetImage', 'ecr:GetDownloadUrlForLayer'], /container-assets/],
      [['ecr:GetAuthorizationToken'], /^"\*"$/],
      [LOGS, /SiteProxyDeploymentLogs/],
    ],
  },
  SiteProxyRolesTaskRole: { stack: 'frontend', grants: [] },
  SigningKeyPairHandlerRole: {
    stack: 'data',
    grants: [[LOGS, /SigningKeyPairHandlerLogs/], [['secretsmanager:GetSecretValue', 'secretsmanager:PutSecretValue'], /SigningKeyPairPrivateKey/]],
  },
};

/** The CDK's own handler roles (Provider framework, auto-delete, upload, default-SG and log-policy handlers). */
const CDK_HANDLER = /Providerframework|Providerwaiterstatemachine|CustomS3AutoDeleteObjects|CustomCDKBucketDeployment|CustomVpcRestrictDefaultSG|AWS679f53fac002430cb0da5b7982bd2287/;

/** R11's wildcard exceptions: services with no resource-level permissions for these actions. */
const WILDCARD_EXCEPTIONS = [
  'ecr:GetAuthorizationToken',
  'ec2:DescribeManagedPrefixLists',
  'cloudfront:CreateInvalidation,cloudfront:GetInvalidation',
];

interface Statement {
  Action: string | string[];
  Resource: unknown;
  Effect: string;
  Condition?: unknown;
}

/** Every statement attached to a role: its inline policies and every AWS::IAM::Policy naming it. */
function statementsOf(template: Template, roleId: string): Statement[] {
  const role = template.toJSON().Resources[roleId] as { Properties: { Policies?: { PolicyDocument: { Statement: Statement[] } }[] } };
  const inline = (role.Properties.Policies ?? []).flatMap((p) => p.PolicyDocument.Statement);
  const attached = resourcesOf(template, 'AWS::IAM::Policy')
    .filter(([, p]) => ((p.Properties!.Roles ?? []) as { Ref?: string }[]).some((r) => r.Ref === roleId))
    .flatMap(([, p]) => (p.Properties!.PolicyDocument as { Statement: Statement[] }).Statement);
  return [...inline, ...attached];
}

const actionsOf = (s: Statement) => [s.Action].flat().sort();
const resourcesOfStatement = (s: Statement) => [s.Resource].flat().map((r) => JSON.stringify(r));

let templates: Record<StackKey, Template>;
let behindCloudFront: Record<StackKey, Template>;

before(() => {
  templates = synthApp().templates;
  behindCloudFront = synthApp({ edge: 'cloudfront' }).templates;
});

describe('roles', () => {
  it('holds exactly the statements of section 8 for every TeamPulse role', () => {
    const seen = new Set<string>();
    for (const [stack, template] of Object.entries(templates) as [StackKey, Template][]) {
      for (const [roleId, role] of resourcesOf(template, 'AWS::IAM::Role')) {
        const key = Object.keys(EXPECTED).find((prefix) => roleId.startsWith(prefix));
        if (key === undefined) {
          assert.match(roleId, CDK_HANDLER, `${stack}/${roleId} is neither a section 8 role nor a CDK handler`);
          continue;
        }
        assert.equal(EXPECTED[key]!.stack, stack, `${roleId} is in ${stack}`);
        seen.add(key);
        assert.equal(role.Properties!.ManagedPolicyArns, undefined, `${roleId} has a managed policy`);
        const statements = statementsOf(template, roleId);
        const expected = EXPECTED[key]!.grants;
        assert.equal(statements.length, expected.length, `${roleId}: ${statements.map((s) => actionsOf(s).join(',')).join(' | ')}`);
        for (const [actions, resource] of expected) {
          const match = statements.find((s) => JSON.stringify(actionsOf(s)) === JSON.stringify([...actions].sort()));
          assert.ok(match, `${roleId} lacks ${actions.join(',')}`);
          assert.equal(match.Effect, 'Allow');
          for (const r of resourcesOfStatement(match)) {
            assert.match(r, resource, `${roleId} ${actions.join(',')} on ${r}`);
          }
        }
      }
    }
    assert.deepEqual([...seen].sort(), Object.keys(EXPECTED).sort(), 'every section 8 role exists');
  });

  it('gives the prefix-list lookup (the AwsCustomResource singleton) only its describe call', () => {
    const [roleId] = resourcesOf(behindCloudFront.network, 'AWS::IAM::Role').find(([id]) => id.startsWith('AWS679f53fac002430cb0da5b7982bd2287'))!;
    assert.deepEqual(
      statementsOf(behindCloudFront.network, roleId).map((s) => `${actionsOf(s).join(',')} ${resourcesOfStatement(s).join(',')}`),
      ['ec2:DescribeManagedPrefixLists "*"'],
    );
  });

  it('scopes RunTask to the cluster and PassRole to the bootstrap roles', () => {
    const [roleId] = resourcesOf(templates.services, 'AWS::IAM::Role').find(([id]) => id.startsWith('DatabaseBootstrapOnEventRole'))!;
    const runTask = statementsOf(templates.services, roleId).find((s) => actionsOf(s).includes('ecs:RunTask'))!;
    assert.match(JSON.stringify(runTask.Condition), /ecs:cluster/);
    const passRole = statementsOf(templates.services, roleId).find((s) => actionsOf(s).includes('iam:PassRole'))!;
    assert.equal(resourcesOfStatement(passRole).length, 2);
  });
});

describe('every statement in the app', () => {
  const all = () =>
    (Object.entries(templates) as [StackKey, Template][]).flatMap(([stack, template]) =>
      resourcesOf(template, 'AWS::IAM::Role').flatMap(([roleId]) => statementsOf(template, roleId).map((s) => ({ stack, roleId, s }))),
    );

  it('uses Resource "*" only for R11\'s exceptions', () => {
    for (const { stack, roleId, s } of all()) {
      if (resourcesOfStatement(s).includes('"*"')) {
        assert.ok(WILDCARD_EXCEPTIONS.includes(actionsOf(s).join(',')), `${stack}/${roleId}: ${actionsOf(s).join(',')} on *`);
      }
    }
  });

  it('never grants a wildcard action', () => {
    for (const { roleId, s } of all()) {
      for (const action of actionsOf(s)) {
        assert.ok(action !== '*' && !action.endsWith(':*'), `${roleId}: ${action}`);
      }
    }
  });

  it('lets no role read the notification entries (slice 8 FR-023)', () => {
    for (const { roleId, s } of all()) {
      const reads = actionsOf(s).filter((a) => ['logs:GetLogEvents', 'logs:FilterLogEvents', 'logs:StartQuery'].includes(a) || a.startsWith('logs:Get*'));
      assert.deepEqual(reads, [], `${roleId} can read logs`);
    }
  });
});
