// What Insight receives from the other stacks, and nothing else (data-model.md section 13, FR-053).
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { PublicApiRoute, ServiceRuntime } from '../service-runtime.ts';

/** Insight's dependencies: its two read tables; it owns no relational database (D16). */
export interface InsightDependencies {
  /** The cluster, subnets, security group, image and public-address flag. */
  readonly runtime: ServiceRuntime;
  /** The ALB listener and the origin secret. */
  readonly route: PublicApiRoute;
  /** The public signing key, plain configuration (D5). */
  readonly publicSigningKey: string;
  /** `insight-user-daily`, a member's own figures. */
  readonly userDailyTable: ITable;
  /** `insight-team-daily`, the team buckets (D25). */
  readonly teamDailyTable: ITable;
}
