// Creates the per-service databases and logins before any service starts (D31, R7, FR-024): a one-off
// Fargate task running bootstrap.sh, run and awaited by a custom resource whose handlers stay outside the VPC.
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { CustomResource, Duration, RemovalPolicy, Stack } from 'aws-cdk-lib';
import type { ISecurityGroup, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import {
  ContainerImage,
  CpuArchitecture,
  FargateTaskDefinition,
  LogDrivers,
  OperatingSystemFamily,
  Secret as EcsSecret,
  type ICluster,
} from 'aws-cdk-lib/aws-ecs';
import { PolicyStatement, Role, ServicePrincipal } from 'aws-cdk-lib/aws-iam';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import { Provider } from 'aws-cdk-lib/custom-resources';
import { Construct } from 'constructs';
import { ProvisioningFunction } from '../../building-blocks/provisioning-function.ts';
import { DATABASE_SERVICES, DB_BOOTSTRAP_LOG_GROUP, type DatabaseService } from '../../config/names.ts';
import type { LambdaRuntimeName } from '../../config/settings.ts';
import { REPOSITORY_ROOT } from '../../config/shared-files.ts';

/** The script, relative to the repository root. */
export const BOOTSTRAP_SCRIPT = 'infra/aws/db-bootstrap/bootstrap.sh';

/** The runner's handlers, relative to the repository root. */
export const BOOTSTRAP_HANDLER = 'infra/aws/src/handlers/database-bootstrap.ts';

/** The Docker official image, mirrored on ECR Public (no Docker Hub limits); nothing is built (R7). */
export const BOOTSTRAP_IMAGE = 'public.ecr.aws/docker/library/postgres:18.6-alpine3.24';

/** What the bootstrap needs. */
export interface DatabaseBootstrapProps {
  /** The cluster the task runs in. */
  readonly cluster: ICluster;
  /** The app subnets. */
  readonly subnets: SubnetSelection;
  /** `svc-sg`, which `db-sg` admits. */
  readonly securityGroup: ISecurityGroup;
  /** True in the assignment variant, so the task reaches ECR Public and Secrets Manager (D13). */
  readonly assignPublicIp: boolean;
  /** The RDS endpoint's host name. */
  readonly databaseEndpoint: string;
  /** The master secret, which only this task reads. */
  readonly masterSecret: ISecret;
  /** The four service database secrets. */
  readonly databaseSecrets: Readonly<Record<DatabaseService, ISecret>>;
  /** The runtime of the handlers (R1). */
  readonly runtime: LambdaRuntimeName;
}

/** The task definition, its runner and the custom resource every service depends on. */
export class DatabaseBootstrap extends Construct {
  /** The custom resource; a service that depends on it starts only after its database exists. */
  readonly resource: CustomResource;
  /** The task definition. */
  readonly taskDefinition: FargateTaskDefinition;

  /** Creates the task and the custom resource that runs it on Create and Update. */
  constructor(scope: Construct, id: string, props: DatabaseBootstrapProps) {
    super(scope, id);
    const script = readFileSync(join(REPOSITORY_ROOT, BOOTSTRAP_SCRIPT), 'utf8');
    const principal = new ServicePrincipal('ecs-tasks.amazonaws.com');
    const executionRole = new Role(this, 'ExecutionRole', { assumedBy: principal, description: 'db-bootstrap: logs and secrets' });
    const taskRole = new Role(this, 'TaskRole', { assumedBy: principal, description: 'db-bootstrap: no AWS calls' });

    this.taskDefinition = new FargateTaskDefinition(this, 'TaskDefinition', {
      family: 'teampulse-db-bootstrap',
      cpu: 256,
      memoryLimitMiB: 512,
      runtimePlatform: { cpuArchitecture: CpuArchitecture.ARM64, operatingSystemFamily: OperatingSystemFamily.LINUX },
      executionRole,
      taskRole,
    });
    const secrets: Record<string, EcsSecret> = {
      PGUSER: EcsSecret.fromSecretsManager(props.masterSecret, 'username'),
      PGPASSWORD: EcsSecret.fromSecretsManager(props.masterSecret, 'password'),
    };
    for (const service of DATABASE_SERVICES) {
      secrets[`${service.toUpperCase()}_DB_PASSWORD`] = EcsSecret.fromSecretsManager(props.databaseSecrets[service], 'password');
    }
    this.taskDefinition.addContainer('db-bootstrap', {
      image: ContainerImage.fromRegistry(BOOTSTRAP_IMAGE),
      essential: true,
      command: ['sh', '-c', script],
      environment: { PGHOST: props.databaseEndpoint, PGPORT: '5432', PGDATABASE: 'postgres', PGSSLMODE: 'require' },
      secrets,
      logging: LogDrivers.awsLogs({
        streamPrefix: 'db-bootstrap',
        logGroup: new LogGroup(this, 'Logs', {
          logGroupName: DB_BOOTSTRAP_LOG_GROUP,
          retention: RetentionDays.ONE_WEEK,
          removalPolicy: RemovalPolicy.DESTROY,
        }),
      }),
    });

    const stack = Stack.of(this);
    const onEvent = new ProvisioningFunction(this, 'OnEvent', {
      entry: BOOTSTRAP_HANDLER,
      handler: 'onEvent',
      runtime: props.runtime,
      timeout: Duration.seconds(60),
      statements: [
        new PolicyStatement({
          actions: ['ecs:RunTask'],
          resources: [this.taskDefinition.taskDefinitionArn],
          conditions: { ArnEquals: { 'ecs:cluster': props.cluster.clusterArn } },
        }),
        new PolicyStatement({ actions: ['iam:PassRole'], resources: [executionRole.roleArn, taskRole.roleArn] }),
      ],
    });
    const isComplete = new ProvisioningFunction(this, 'IsComplete', {
      entry: BOOTSTRAP_HANDLER,
      handler: 'isComplete',
      runtime: props.runtime,
      timeout: Duration.seconds(30),
      statements: [
        new PolicyStatement({
          actions: ['ecs:DescribeTasks'],
          resources: [stack.formatArn({ service: 'ecs', resource: 'task', resourceName: `${props.cluster.clusterName}/*` })],
        }),
      ],
    });
    const provider = new Provider(this, 'Provider', {
      onEventHandler: onEvent.function,
      isCompleteHandler: isComplete.function,
      queryInterval: Duration.seconds(15),
      totalTimeout: Duration.minutes(15),
      logGroup: new LogGroup(this, 'ProviderLogs', { retention: RetentionDays.ONE_WEEK, removalPolicy: RemovalPolicy.DESTROY }),
    });

    this.resource = new CustomResource(this, 'Resource', {
      serviceToken: provider.serviceToken,
      resourceType: 'Custom::DatabaseBootstrap',
      properties: {
        Cluster: props.cluster.clusterName,
        TaskDefinitionArn: this.taskDefinition.taskDefinitionArn,
        Subnets: props.cluster.vpc.selectSubnets(props.subnets).subnetIds,
        SecurityGroup: props.securityGroup.securityGroupId,
        AssignPublicIp: props.assignPublicIp ? 'ENABLED' : 'DISABLED',
        // A change of the script or of a secret re-runs it (R7).
        ScriptHash: createHash('sha256').update(script).digest('hex'),
        SecretArns: [props.masterSecret.secretArn, ...DATABASE_SERVICES.map((s) => props.databaseSecrets[s].secretArn)],
      },
    });
  }
}
