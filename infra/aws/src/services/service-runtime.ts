// The two dependency interfaces the service folders share (data-model.md section 13, R18): what
// every service runs on, and what every public service's route attaches to.
import type { ISecurityGroup, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import type { IRepository } from 'aws-cdk-lib/aws-ecr';
import type { ICluster } from 'aws-cdk-lib/aws-ecs';
import type { IApplicationListener } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';

/** What every service runs on: given to all six. */
export interface ServiceRuntime {
  /** The ECS cluster `teampulse`. */
  readonly cluster: ICluster;
  /** The app subnets. */
  readonly subnets: SubnetSelection;
  /** `svc-sg`. */
  readonly securityGroup: ISecurityGroup;
  /** True in the assignment variant, where tasks reach AWS through the Internet Gateway (D13). */
  readonly assignPublicIp: boolean;
  /** The image tag the deployment pushed (R2). */
  readonly imageTag: string;
  /** The service's own repository, `teampulse/<service>` (FR-020). */
  readonly repository: IRepository;
}

/** What a public service's route attaches to: given to the five services behind the ALB (D3). */
export interface PublicApiRoute {
  /** The ALB's HTTP listener. */
  readonly listener: IApplicationListener;
  /** The `X-Origin-Verify` secret, used only as a dynamic reference (R5). */
  readonly originSecret: ISecret;
}
