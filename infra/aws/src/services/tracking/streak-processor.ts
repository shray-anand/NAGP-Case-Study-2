// The `streak-processor` Lambda, owned by Event Tracking (D9): streaks from ActivityLogged, publishing StreakUpdated (D9, R10). Built on ConsumerFunction from
// backend/lambdas/streak-processor/src/handler.ts, with data-model.md sections 7 and 8 `streak-processor` rows.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { ConsumerFunction } from '../../building-blocks/consumer-function.ts';
import type { LambdaRuntimeName } from '../../config/settings.ts';

/** The handler's source, relative to the repository root. */
export const STREAK_PROCESSOR_ENTRY = 'backend/lambdas/streak-processor/src/handler.ts';

/** The DynamoDB actions the consumer's store calls, transactional writes included (R11). */
const TABLE_ACTIONS = [
  'dynamodb:GetItem',
  'dynamodb:PutItem',
  'dynamodb:UpdateItem',
  'dynamodb:DeleteItem',
  'dynamodb:Query',
  'dynamodb:ConditionCheckItem',
] as const;

/** What `streak-processor` receives, and nothing else (data-model.md section 13). */
export interface StreakProcessorDependencies {
  /** The `teampulse` bus it publishes to. */
  readonly bus: IEventBus;
  /** `tracking-streaks`. */
  readonly streaksTable: ITable;
}

/** `streak-processor`, with its own dead-letter queue and log group. */
export class StreakProcessor extends Construct {
  /** The function, its dead-letter queue, log group and role. */
  readonly consumer: ConsumerFunction;

  /** Creates the consumer from its dependencies only. */
  constructor(scope: Construct, id: string, deps: StreakProcessorDependencies, runtime: LambdaRuntimeName) {
    super(scope, id);
    this.consumer = new ConsumerFunction(this, 'Consumer', {
      functionName: 'streak-processor',
      entry: STREAK_PROCESSOR_ENTRY,
      runtime,
      environment: {
        EVENT_BUS_NAME: deps.bus.eventBusName,
        STREAK_PROCESSOR_TABLE_NAME: deps.streaksTable.tableName,
      },
      deadLetterQueueSetting: 'STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL',
      statements: [
        new PolicyStatement({ actions: [...TABLE_ACTIONS], resources: [deps.streaksTable.tableArn] }),
        new PolicyStatement({ actions: ['events:PutEvents'], resources: [deps.bus.eventBusArn] }),
      ],
    });
  }
}
