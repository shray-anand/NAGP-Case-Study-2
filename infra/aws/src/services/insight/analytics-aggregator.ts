// The `analytics-aggregator` Lambda, owned by Insight (D9): member days and team buckets (D25, R10); it publishes nothing. Built on ConsumerFunction from
// backend/lambdas/analytics-aggregator/src/handler.ts, with data-model.md sections 7 and 8 `analytics-aggregator` rows.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { ConsumerFunction } from '../../building-blocks/consumer-function.ts';
import type { LambdaRuntimeName } from '../../config/settings.ts';

/** The handler's source, relative to the repository root. */
export const ANALYTICS_AGGREGATOR_ENTRY = 'backend/lambdas/analytics-aggregator/src/handler.ts';

/** The DynamoDB actions the consumer's store calls, transactional writes included (R11). */
const TABLE_ACTIONS = [
  'dynamodb:GetItem',
  'dynamodb:PutItem',
  'dynamodb:UpdateItem',
  'dynamodb:DeleteItem',
  'dynamodb:Query',
  'dynamodb:ConditionCheckItem',
] as const;

/** What `analytics-aggregator` receives, and nothing else (data-model.md section 13). */
export interface AnalyticsAggregatorDependencies {
  /** The bus's name only, for `EVENT_BUS_NAME`, which every consumer requires; no publish grant. */
  readonly busName: string;
  /** `insight-user-daily`. */
  readonly userDailyTable: ITable;
  /** `insight-team-daily`. */
  readonly teamDailyTable: ITable;
}

/** `analytics-aggregator`, with its own dead-letter queue and log group. */
export class AnalyticsAggregator extends Construct {
  /** The function, its dead-letter queue, log group and role. */
  readonly consumer: ConsumerFunction;

  /** Creates the consumer from its dependencies only. */
  constructor(scope: Construct, id: string, deps: AnalyticsAggregatorDependencies, runtime: LambdaRuntimeName) {
    super(scope, id);
    this.consumer = new ConsumerFunction(this, 'Consumer', {
      functionName: 'analytics-aggregator',
      entry: ANALYTICS_AGGREGATOR_ENTRY,
      runtime,
      environment: {
        EVENT_BUS_NAME: deps.busName,
        ANALYTICS_AGGREGATOR_TABLE_NAME: deps.userDailyTable.tableName,
        ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME: deps.teamDailyTable.tableName,
      },
      deadLetterQueueSetting: 'ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL',
      statements: [
        new PolicyStatement({ actions: [...TABLE_ACTIONS], resources: [deps.userDailyTable.tableArn, deps.teamDailyTable.tableArn] }),
      ],
    });
  }
}
