// What Challenge receives from the other stacks, and nothing else (data-model.md section 13, FR-053).
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { PublicApiRoute, ServiceRuntime } from '../service-runtime.ts';

/** Challenge's dependencies: its database, the bus and its progress table. */
export interface ChallengeDependencies {
  /** The cluster, subnets, security group, image and public-address flag. */
  readonly runtime: ServiceRuntime;
  /** The ALB listener and the origin secret. */
  readonly route: PublicApiRoute;
  /** The RDS endpoint's host name. */
  readonly databaseEndpoint: string;
  /** The `challenge` database secret (`challenge_svc`). */
  readonly databaseSecret: ISecret;
  /** The public signing key, plain configuration (D5). */
  readonly publicSigningKey: string;
  /** The `teampulse` bus (D20). */
  readonly bus: IEventBus;
  /** `challenge-progress`, which its progress, leaderboard and badge reads use (D23). */
  readonly progressTable: ITable;
}
