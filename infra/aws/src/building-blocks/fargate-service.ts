// A service-agnostic Fargate service (R6, R18): ARM64 task definition, one container on 8080 with
// the /health check and awslogs, and a service with circuit-breaker rollback (FR-005, D34).
import { Duration, RemovalPolicy } from 'aws-cdk-lib';
import {
  AppProtocol,
  CpuArchitecture,
  FargatePlatformVersion,
  FargateService as EcsFargateService,
  FargateTaskDefinition,
  LogDrivers,
  OperatingSystemFamily,
  Protocol,
  type ContainerDefinition,
  type ContainerImage,
  type Secret as EcsSecret,
  type ServiceConnectProps,
} from 'aws-cdk-lib/aws-ecs';
import type { IRole } from 'aws-cdk-lib/aws-iam';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { SERVICE_PORT, serviceLogGroupName } from '../config/names.ts';
import type { TaskPlacement } from '../services/service-runtime.ts';

/** The container port mapping's name, which Service Connect refers to. */
export const PORT_MAPPING_NAME = 'http';

/** What makes one service different from another. */
export interface FargateServiceProps {
  /** The service's name: the ECS service, the container and the log group are named after it. */
  readonly name: string;
  /** The cluster, subnets, security group and public-address flag. */
  readonly runtime: TaskPlacement;
  /** The container image: a service's own repository, or the site proxy's CDK-built image (D36). */
  readonly image: ContainerImage;
  /** Plain configuration (data-model.md section 6.1). */
  readonly environment: Readonly<Record<string, string>>;
  /** ECS secrets, by setting name (data-model.md section 6.2). */
  readonly secrets: Readonly<Record<string, EcsSecret>>;
  /** The role ECS uses to pull the image, write logs and read the secrets. */
  readonly executionRole: IRole;
  /** The role the application's AWS calls use. */
  readonly taskRole: IRole;
  /** True when an ALB target group health-checks the service, so the grace period applies. */
  readonly loadBalanced: boolean;
  /** Service Connect, for Habit (server) and Event Tracking (client) only (D2). */
  readonly serviceConnect?: ServiceConnectProps;
}

/** The task definition, container, log group and ECS service of one microservice or the site proxy. */
export class FargateService extends Construct {
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** The task definition. */
  readonly taskDefinition: FargateTaskDefinition;
  /** The service's only container. */
  readonly container: ContainerDefinition;
  /** `/teampulse/services/<name>`, 7 days (R12). */
  readonly logGroup: LogGroup;

  /** Creates everything for one service. */
  constructor(scope: Construct, id: string, props: FargateServiceProps) {
    super(scope, id);
    const { name, runtime } = props;

    this.logGroup = new LogGroup(this, 'Logs', {
      logGroupName: serviceLogGroupName(name),
      retention: RetentionDays.ONE_WEEK,
      removalPolicy: RemovalPolicy.DESTROY,
    });

    this.taskDefinition = new FargateTaskDefinition(this, 'TaskDefinition', {
      family: `teampulse-${name}`,
      cpu: 256,
      memoryLimitMiB: 512,
      runtimePlatform: { cpuArchitecture: CpuArchitecture.ARM64, operatingSystemFamily: OperatingSystemFamily.LINUX },
      executionRole: props.executionRole,
      taskRole: props.taskRole,
    });

    this.container = this.taskDefinition.addContainer(name, {
      image: props.image,
      essential: true,
      portMappings: [
        { name: PORT_MAPPING_NAME, containerPort: SERVICE_PORT, protocol: Protocol.TCP, appProtocol: AppProtocol.http },
      ],
      environment: { ...props.environment },
      secrets: { ...props.secrets },
      logging: LogDrivers.awsLogs({ logGroup: this.logGroup, streamPrefix: name }),
      // ECS ignores the image's HEALTHCHECK; busybox wget tries ::1 first for localhost (CLAUDE.md).
      healthCheck: {
        command: ['CMD-SHELL', `wget -qO- http://127.0.0.1:${SERVICE_PORT}/health > /dev/null || exit 1`],
        interval: Duration.seconds(15),
        timeout: Duration.seconds(5),
        retries: 3,
        startPeriod: Duration.seconds(120),
      },
    });

    this.service = new EcsFargateService(this, 'Service', {
      serviceName: name,
      cluster: runtime.cluster,
      taskDefinition: this.taskDefinition,
      platformVersion: FargatePlatformVersion.LATEST,
      desiredCount: 1,
      minHealthyPercent: 100,
      maxHealthyPercent: 200,
      circuitBreaker: { enable: true, rollback: true },
      // Migrations run at startup; the ALB waits before judging a new task (R6).
      healthCheckGracePeriod: props.loadBalanced ? Duration.seconds(120) : undefined,
      vpcSubnets: runtime.subnets,
      securityGroups: [runtime.securityGroup],
      assignPublicIp: runtime.assignPublicIp,
      enableExecuteCommand: false,
      serviceConnectConfiguration: props.serviceConnect,
    });
  }
}
