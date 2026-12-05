// What Event Tracking receives from the other stacks, and nothing else (data-model.md section 13, FR-053).
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { INamespace } from 'aws-cdk-lib/aws-servicediscovery';
import type { PublicApiRoute, ServiceRuntime } from '../service-runtime.ts';

/** Event Tracking's dependencies: its database, the bus, its streak table and Service Connect. */
export interface TrackingDependencies {
  /** The cluster, subnets, security group, image and public-address flag. */
  readonly runtime: ServiceRuntime;
  /** The ALB listener and the origin secret. */
  readonly route: PublicApiRoute;
  /** The RDS endpoint's host name. */
  readonly databaseEndpoint: string;
  /** The `tracking` database secret (`tracking_svc`). */
  readonly databaseSecret: ISecret;
  /** The public signing key, plain configuration (D5). */
  readonly publicSigningKey: string;
  /** The `teampulse` bus (D20). */
  readonly bus: IEventBus;
  /** `tracking-streaks`, which its streak reads use (D9). */
  readonly streaksTable: ITable;
  /** The Service Connect namespace it finds Habit in (D2). */
  readonly serviceConnectNamespace: INamespace;
}
