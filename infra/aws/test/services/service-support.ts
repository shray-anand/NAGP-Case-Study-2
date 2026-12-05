// Checks shared by the six service tests, each of which builds its service alone in a stand-in stack
// (FR-018, FR-021, FR-053, data-model.md sections 6, 8 and 13, R18).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { Template } from 'aws-cdk-lib/assertions';
import ts from 'typescript';
import { TEST_ACCOUNT, WORKSPACE, resourcesOf, standInStack, statementsOfRole, type StandIn } from '../helpers.ts';

/** The stand-in region. */
export const REGION = 'us-east-1';

/** The public key every stand-in passes. */
export const PUBLIC_KEY = '-----BEGIN PUBLIC KEY-----\nstand-in\n-----END PUBLIC KEY-----';

/** The database endpoint every stand-in passes. */
export const DATABASE_ENDPOINT = 'db.stand-in.internal';

/** One service built alone: its template and the parts every test reads. */
export interface BuiltAlone {
  /** The stand-in stack's template. */
  readonly template: Template;
  /** The service's only container definition. */
  readonly container: Record<string, unknown>;
  /** The task definition's properties. */
  readonly taskDefinition: Record<string, unknown>;
  /** The ECS service's properties. */
  readonly service: Record<string, unknown>;
  /** The execution role's statements. */
  readonly executionStatements: Statement[];
  /** The task role's statements. */
  readonly taskStatements: Statement[];
}

/** An IAM statement as synthesized. */
export interface Statement {
  /** One action or several. */
  readonly Action: string | string[];
  /** One resource or several. */
  readonly Resource: unknown;
  /** The condition, if any. */
  readonly Condition?: unknown;
}

/** Builds one service into a fresh stand-in stack and reads its parts. */
export function buildAlone(name: string, build: (standIn: StandIn) => void): BuiltAlone {
  const standIn = standInStack();
  build(standIn);
  const template = Template.fromStack(standIn.stack);
  const definitions = resourcesOf(template, 'AWS::ECS::TaskDefinition');
  assert.equal(definitions.length, 1);
  const taskDefinition = definitions[0]![1].Properties!;
  const containers = taskDefinition.ContainerDefinitions as Record<string, unknown>[];
  assert.equal(containers.length, 1);
  const services = resourcesOf(template, 'AWS::ECS::Service');
  assert.equal(services.length, 1);
  const role = (purpose: string) => {
    const found = resourcesOf(template, 'AWS::IAM::Role').filter(([, r]) => r.Properties!.Description === `${name}: ${purpose}`);
    assert.equal(found.length, 1, `one ${purpose} role`);
    return found[0]![0];
  };
  return {
    template,
    container: containers[0]!,
    taskDefinition,
    service: services[0]![1].Properties!,
    executionStatements: statementsOfRole(template, role('image pull, logs and its own secrets')),
    taskStatements: statementsOfRole(template, role('application calls')),
  };
}

/** A stand-in secret's ARN, as `standIn.secret(name)` imports it. */
export function secretArn(name: string): string {
  return `arn:aws:secretsmanager:${REGION}:${TEST_ACCOUNT}:secret:${name}-AbCdEf`;
}

/** A stand-in table's ARN. */
export function tableArn(name: string): string {
  return `arn:aws:dynamodb:${REGION}:${TEST_ACCOUNT}:table/${name}`;
}

/** The stand-in bus's ARN. */
export const BUS_ARN = `arn:aws:events:${REGION}:${TEST_ACCOUNT}:event-bus/teampulse`;

/** The environment every service has (data-model.md section 6.1, first two rows). */
export const BASE_ENVIRONMENT = { Logging__LogLevel__Default: 'Information', AWS_REGION: REGION } as const;

/** The token settings of the five API services (section 6.1). */
export const AUTH_ENVIRONMENT = {
  Auth__Issuer: 'teampulse-identity',
  Auth__Audience: 'teampulse-api',
  Auth__PublicKeyPem: PUBLIC_KEY,
} as const;

/** The database settings of a service with a database (section 6.1). */
export function databaseEnvironment(service: string): Record<string, string> {
  return { Database__Host: DATABASE_ENDPOINT, Database__Name: service, Database__Username: `${service}_svc` };
}

/** Checks the common deployment of section 6: image, platform, size, port, health, logs, count. */
export function assertDeployment(built: BuiltAlone, name: string): void {
  const { container, taskDefinition, service, template } = built;
  assert.equal(container.Name, name);
  assert.match(JSON.stringify(container.Image), new RegExp(`/teampulse/${name}:test"`));
  assert.deepEqual(taskDefinition.RuntimePlatform, { CpuArchitecture: 'ARM64', OperatingSystemFamily: 'LINUX' });
  assert.equal(taskDefinition.Cpu, '256');
  assert.equal(taskDefinition.Memory, '512');
  assert.deepEqual(taskDefinition.RequiresCompatibilities, ['FARGATE']);
  assert.deepEqual((container.PortMappings as { ContainerPort: number }[]).map((p) => p.ContainerPort), [8080]);
  assert.match(JSON.stringify(container.HealthCheck), /127\.0\.0\.1:8080\/health/);
  template.hasResourceProperties('AWS::Logs::LogGroup', { LogGroupName: `/teampulse/services/${name}`, RetentionInDays: 7 });
  assert.equal(service.DesiredCount, 1);
  assert.equal(service.LaunchType, 'FARGATE');
  assert.deepEqual(service.DeploymentConfiguration, {
    DeploymentCircuitBreaker: { Enable: true, Rollback: true },
    MaximumPercent: 200,
    MinimumHealthyPercent: 100,
  });
  template.hasResourceProperties('AWS::ApplicationAutoScaling::ScalableTarget', { MinCapacity: 1, MaxCapacity: 2 });
}

/** Checks the container's environment is exactly `expected` (section 6.1). */
export function assertEnvironment(built: BuiltAlone, expected: Record<string, unknown>): void {
  const entries = (built.container.Environment ?? []) as { Name: string; Value: unknown }[];
  assert.deepEqual(Object.fromEntries(entries.map((e) => [e.Name, e.Value])), expected);
}

/** Checks the container's secrets are exactly `expected`, name to `ValueFrom` (section 6.2). */
export function assertSecrets(built: BuiltAlone, expected: Record<string, unknown>): void {
  const entries = (built.container.Secrets ?? []) as { Name: string; ValueFrom: unknown }[];
  assert.deepEqual(Object.fromEntries(entries.map((e) => [e.Name, e.ValueFrom])), expected);
}

/** Checks the execution role of section 8: its repository, logs and exactly its secrets. */
export function assertExecutionRole(built: BuiltAlone, name: string, secrets: readonly string[]): void {
  const byActions = (actions: string[]) =>
    built.executionStatements.filter((s) => JSON.stringify([s.Action].flat().sort()) === JSON.stringify(actions));
  const pull = byActions(['ecr:BatchCheckLayerAvailability', 'ecr:BatchGetImage', 'ecr:GetDownloadUrlForLayer']);
  assert.deepEqual(pull.map((s) => s.Resource), [`arn:aws:ecr:${REGION}:${TEST_ACCOUNT}:repository/teampulse/${name}`]);
  assert.deepEqual(byActions(['ecr:GetAuthorizationToken']).map((s) => s.Resource), ['*']);
  const logs = byActions(['logs:CreateLogStream', 'logs:PutLogEvents']);
  assert.equal(logs.length, 1);
  assert.match(JSON.stringify(logs[0]!.Resource), /Logs[0-9A-F]{8}","Arn"/);
  const read = byActions(['secretsmanager:DescribeSecret', 'secretsmanager:GetSecretValue']);
  const readResources = read.flatMap((s) => [s.Resource].flat()).map(String).sort();
  assert.deepEqual(readResources, secrets.map(secretArn).sort());
  assert.equal(built.executionStatements.length, 3 + read.length);
}

/** The task role's statements as `actions -> resources` lines, sorted (section 8). */
export function taskGrants(built: BuiltAlone): string[] {
  return built.taskStatements
    .map((s) => `${[s.Action].flat().sort().join(',')} -> ${[s.Resource].flat().map((r) => (typeof r === 'string' ? r : JSON.stringify(r))).sort().join(',')}`)
    .sort();
}

/** Checks the listener rule: its paths, the origin header condition and the priority (section 6). */
export function assertRoute(built: BuiltAlone, paths: readonly string[], priority: number): void {
  const rules = resourcesOf(built.template, 'AWS::ElasticLoadBalancingV2::ListenerRule');
  assert.equal(rules.length, 1);
  const rule = rules[0]![1].Properties!;
  assert.equal(rule.Priority, priority);
  const conditions = rule.Conditions as { Field: string; HttpHeaderConfig?: { HttpHeaderName: string; Values: string[] }; PathPatternConfig?: { Values: string[] } }[];
  const header = conditions.find((c) => c.Field === 'http-header')!;
  assert.equal(header.HttpHeaderConfig!.HttpHeaderName, 'X-Origin-Verify');
  assert.deepEqual(header.HttpHeaderConfig!.Values, [`{{resolve:secretsmanager:${secretArn('origin')}:SecretString:::}}`]);
  assert.deepEqual(conditions.find((c) => c.Field === 'path-pattern')!.PathPatternConfig!.Values, paths);
  built.template.hasResourceProperties('AWS::ElasticLoadBalancingV2::TargetGroup', {
    Port: 8080,
    TargetType: 'ip',
    HealthCheckPath: '/health',
  });
  assert.equal((built.service.LoadBalancers as unknown[]).length, 1);
}

/** The target-tracking signals the service scales on (`ECSServiceAverageCPUUtilization`, ...). */
export function scalingSignals(built: BuiltAlone): string[] {
  return resourcesOf(built.template, 'AWS::ApplicationAutoScaling::ScalingPolicy')
    .map(([, p]) => (p.Properties!.TargetTrackingScalingPolicyConfiguration as { PredefinedMetricSpecification: { PredefinedMetricType: string } }).PredefinedMetricSpecification.PredefinedMetricType)
    .sort();
}

/** The two signals of a public service: CPU and requests per target (R6). */
export const CPU_AND_REQUESTS = ['ALBRequestCountPerTarget', 'ECSServiceAverageCPUUtilization'];

/**
 * The property names of the folder's dependencies interface, and the type its service's constructor
 * takes, read from the source with the TypeScript compiler (FR-053).
 */
export function declaredDependencies(folder: string, serviceFile: string): { interfaceName: string; keys: string[]; constructorType: string } {
  const read = (file: string) => ts.createSourceFile(file, readFileSync(join(WORKSPACE, 'src/services', folder, file), 'utf8'), ts.ScriptTarget.Latest, true);
  const dependencies = read('dependencies.ts');
  const declarations = dependencies.statements.filter(ts.isInterfaceDeclaration);
  assert.equal(declarations.length, 1, 'dependencies.ts declares one interface');
  const declaration = declarations[0]!;
  const keys = declaration.members.filter(ts.isPropertySignature).map((m) => m.name.getText(dependencies)).sort();
  let constructorType = '';
  const service = read(serviceFile);
  const visit = (node: ts.Node): void => {
    if (ts.isConstructorDeclaration(node)) {
      const parameters = node.parameters;
      constructorType = parameters[parameters.length - 1]!.type!.getText(service);
      assert.equal(parameters.length, 3, 'the constructor takes scope, id and the dependencies only');
    }
    ts.forEachChild(node, visit);
  };
  visit(service);
  return { interfaceName: declaration.name.text, keys, constructorType };
}
