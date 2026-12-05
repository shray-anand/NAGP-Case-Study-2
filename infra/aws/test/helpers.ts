// Test helpers (FR-043, FR-053, R14): synthesize the whole app in-process with cdk.json's feature
// flags, and a stand-in stack for building one service or Lambda alone.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { App, Stack } from 'aws-cdk-lib';
import { Template } from 'aws-cdk-lib/assertions';
import { Table, type ITable } from 'aws-cdk-lib/aws-dynamodb';
import { SubnetType, Vpc, SecurityGroup } from 'aws-cdk-lib/aws-ec2';
import { Repository } from 'aws-cdk-lib/aws-ecr';
import { Cluster } from 'aws-cdk-lib/aws-ecs';
import { ApplicationLoadBalancer, ListenerAction } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import { EventBus } from 'aws-cdk-lib/aws-events';
import { Secret, type ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import { NamespaceType, type INamespace } from 'aws-cdk-lib/aws-servicediscovery';
import { Queue, type IQueue } from 'aws-cdk-lib/aws-sqs';
import { compose, type TeamPulseStacks } from '../bin/teampulse.ts';
import { repositoryName, type ServiceName } from '../src/config/names.ts';
import type { PublicApiRoute, ServiceRuntime } from '../src/services/service-runtime.ts';

/** The CDK workspace's folder. */
export const WORKSPACE = join(import.meta.dirname, '..');

/** The fixture standing in for the app's static build (R14). */
export const FIXTURE_BUILD = 'infra/aws/test/fixtures/frontend-build';

/** The account and region the stand-in ARNs use. */
export const TEST_ACCOUNT = '111111111111';

/** The stack keys of `TeamPulseStacks`. */
export type StackKey = 'registry' | 'network' | 'data' | 'eventing' | 'services' | 'frontend' | 'monitoring';

/** A synthesized app: its stacks and each stack's template. */
export interface SynthesizedApp {
  /** The stacks. */
  readonly stacks: TeamPulseStacks;
  /** The templates by stack key. */
  readonly templates: Readonly<Record<StackKey, Template>>;
}

/** cdk.json's context: the feature flags the CLI would pass. */
export function cdkJsonContext(): Record<string, unknown> {
  return (JSON.parse(readFileSync(join(WORKSPACE, 'cdk.json'), 'utf8')) as { context: Record<string, unknown> }).context;
}

/** A new App with cdk.json's flags, the test defaults and `context` on top. */
export function testApp(context: Record<string, unknown> = {}): App {
  return new App({ context: { ...cdkJsonContext(), imageTag: 'test', frontendBuildPath: FIXTURE_BUILD, ...context } });
}

/** Synthesizes the whole app with the given context values. */
export function synthApp(context: Record<string, unknown> = {}): SynthesizedApp {
  const stacks = compose(testApp(context));
  const keys: StackKey[] = ['registry', 'network', 'data', 'eventing', 'services', 'frontend', 'monitoring'];
  const templates = Object.fromEntries(keys.map((k) => [k, Template.fromStack(stacks[k])])) as Record<StackKey, Template>;
  return { stacks, templates };
}

/** Stand-in resources for one service or Lambda, so each can be built alone (FR-053). */
export interface StandIn {
  /** The otherwise empty stack. */
  readonly stack: Stack;
  /** A `ServiceRuntime` for the service. */
  runtime(service: ServiceName): ServiceRuntime;
  /** The listener and the origin secret. */
  readonly route: PublicApiRoute;
  /** A Service Connect namespace. */
  readonly namespace: INamespace;
  /** The bus, imported by name. */
  readonly bus: EventBus | ReturnType<typeof EventBus.fromEventBusName>;
  /** A table imported by name. */
  table(name: string): ITable;
  /** A secret imported by complete ARN. */
  secret(name: string): ISecret;
  /** A queue imported by ARN. */
  queue(name: string): IQueue;
}

/** An empty stack with a test VPC, cluster and listener, and imported stand-ins (R18). */
export function standInStack(): StandIn {
  const app = new App({ context: cdkJsonContext() });
  const stack = new Stack(app, 'StandIn', { env: { account: TEST_ACCOUNT, region: 'us-east-1' } });
  const vpc = new Vpc(stack, 'Vpc', {
    maxAzs: 2,
    natGateways: 0,
    subnetConfiguration: [{ name: 'public', subnetType: SubnetType.PUBLIC }, { name: 'app', subnetType: SubnetType.PUBLIC }],
  });
  const cluster = new Cluster(stack, 'Cluster', { vpc, clusterName: 'teampulse' });
  const namespace = cluster.addDefaultCloudMapNamespace({ name: 'teampulse.local', type: NamespaceType.HTTP, useForServiceConnect: true });
  const alb = new ApplicationLoadBalancer(stack, 'Alb', { vpc, internetFacing: true });
  const listener = alb.addListener('Http', { port: 80, open: false, defaultAction: ListenerAction.fixedResponse(403) });
  const securityGroup = new SecurityGroup(stack, 'Sg', { vpc });
  const secret = (name: string) =>
    Secret.fromSecretCompleteArn(stack, `Secret-${name}`, `arn:aws:secretsmanager:us-east-1:${TEST_ACCOUNT}:secret:${name}-AbCdEf`);
  const originSecret = secret('origin');
  return {
    stack,
    runtime: (service) => ({
      cluster,
      subnets: { subnetGroupName: 'app' },
      securityGroup,
      assignPublicIp: true,
      imageTag: 'test',
      repository: Repository.fromRepositoryName(stack, `Repo-${service}`, repositoryName(service)),
    }),
    route: { listener, originSecret },
    namespace,
    bus: EventBus.fromEventBusName(stack, 'Bus', 'teampulse'),
    table: (name) => Table.fromTableName(stack, `Table-${name}`, name),
    secret,
    queue: (name) => Queue.fromQueueArn(stack, `Queue-${name}`, `arn:aws:sqs:us-east-1:${TEST_ACCOUNT}:${name}`),
  };
}

/** Every resource of a type in a template, as `[logicalId, resource]` pairs. */
export function resourcesOf(template: Template, type: string): [string, { Properties?: Record<string, unknown> } & Record<string, unknown>][] {
  return Object.entries(template.findResources(type)) as [string, { Properties?: Record<string, unknown> } & Record<string, unknown>][];
}

/** A container definition's environment as a plain object. */
export function environmentOf(container: Record<string, unknown>): Record<string, unknown> {
  const entries = (container.Environment ?? []) as { Name: string; Value: unknown }[];
  return Object.fromEntries(entries.map((e) => [e.Name, e.Value]));
}

/** A container definition's secrets as a map of name to `ValueFrom`. */
export function secretsOf(container: Record<string, unknown>): Record<string, unknown> {
  const entries = (container.Secrets ?? []) as { Name: string; ValueFrom: unknown }[];
  return Object.fromEntries(entries.map((e) => [e.Name, e.ValueFrom]));
}

/** The statements of every policy attached to the role with the given logical ID. */
export function statementsOfRole(template: Template, roleLogicalId: string): { Action: string | string[]; Resource: unknown; Condition?: unknown }[] {
  const statements: { Action: string | string[]; Resource: unknown; Condition?: unknown }[] = [];
  for (const [, policy] of resourcesOf(template, 'AWS::IAM::Policy')) {
    const roles = (policy.Properties?.Roles ?? []) as { Ref?: string }[];
    if (roles.some((r) => r.Ref === roleLogicalId)) {
      statements.push(...((policy.Properties?.PolicyDocument as { Statement: [] }).Statement));
    }
  }
  return statements;
}

/** The sorted list of actions across statements. */
export function actionsOf(statements: readonly { Action: string | string[] }[]): string[] {
  return statements.flatMap((s) => (Array.isArray(s.Action) ? s.Action : [s.Action])).sort();
}
