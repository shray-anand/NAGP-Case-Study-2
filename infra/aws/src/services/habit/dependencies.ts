// What Habit receives from the other stacks, and nothing else (data-model.md section 13, FR-053).
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { INamespace } from 'aws-cdk-lib/aws-servicediscovery';
import type { PublicApiRoute, ServiceRuntime } from '../service-runtime.ts';

/** Habit's dependencies: its database, the bus its outbox publishes to, and Service Connect. */
export interface HabitDependencies {
  /** The cluster, subnets, security group, image and public-address flag. */
  readonly runtime: ServiceRuntime;
  /** The ALB listener and the origin secret. */
  readonly route: PublicApiRoute;
  /** The RDS endpoint's host name. */
  readonly databaseEndpoint: string;
  /** The `habit` database secret (`habit_svc`). */
  readonly databaseSecret: ISecret;
  /** The public signing key, plain configuration (D5). */
  readonly publicSigningKey: string;
  /** The `teampulse` bus (D20). */
  readonly bus: IEventBus;
  /** The Service Connect namespace Event Tracking finds Habit in (D2). */
  readonly serviceConnectNamespace: INamespace;
}
