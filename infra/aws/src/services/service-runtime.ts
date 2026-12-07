// The two dependency interfaces the service folders share (data-model.md section 13, R18): what
// every service runs on, and what every public service's route attaches to.
import type { ISecurityGroup, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import type { IRepository } from 'aws-cdk-lib/aws-ecr';
import { ContainerImage, type ICluster } from 'aws-cdk-lib/aws-ecs';
import type { IApplicationListener } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';

/** Where a task runs: the six services and the site proxy (D36) share it. */
export interface TaskPlacement {
  /** The ECS cluster `teampulse`. */
  readonly cluster: ICluster;
  /** The app subnets. */
  readonly subnets: SubnetSelection;
  /** `svc-sg`. */
  readonly securityGroup: ISecurityGroup;
  /** True in the assignment variant, where tasks reach AWS through the Internet Gateway (D13). */
  readonly assignPublicIp: boolean;
}

/** What every service runs on: given to all six. */
export interface ServiceRuntime extends TaskPlacement {
  /** The image tag the deployment pushed (R2). */
  readonly imageTag: string;
  /** The service's own repository, `teampulse/<service>` (FR-020). */
  readonly repository: IRepository;
}

/** What a public service's route attaches to: given to the five services behind the ALB (D3). */
export interface PublicApiRoute {
  /** The ALB's HTTP listener. */
  readonly listener: IApplicationListener;
  /**
   * The `X-Origin-Verify` secret the rules require, used only as a dynamic reference (R5); undefined
   * when the ALB is the edge and no header is required (D36).
   */
  readonly originSecret: ISecret | undefined;
}

/** A service's image: its own repository at the deployment's tag (FR-020, R2). */
export function serviceImage(runtime: ServiceRuntime): ContainerImage {
  return ContainerImage.fromEcrRepository(runtime.repository, runtime.imageTag);
}
