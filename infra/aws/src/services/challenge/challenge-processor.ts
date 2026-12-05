// The `challenge-processor` Lambda, owned by Challenge (D9): progress, standings and badges, publishing ChallengeProgressUpdated and BadgeAwarded (D23, R10). Built on ConsumerFunction from
// backend/lambdas/challenge-processor/src/handler.ts, with data-model.md sections 7 and 8 `challenge-processor` rows.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { ConsumerFunction } from '../../building-blocks/consumer-function.ts';
import type { LambdaRuntimeName } from '../../config/settings.ts';

/** The handler's source, relative to the repository root. */
export const CHALLENGE_PROCESSOR_ENTRY = 'backend/lambdas/challenge-processor/src/handler.ts';

/** The DynamoDB actions the consumer's store calls, transactional writes included (R11). */
const TABLE_ACTIONS = [
  'dynamodb:GetItem',
  'dynamodb:PutItem',
  'dynamodb:UpdateItem',
  'dynamodb:DeleteItem',
  'dynamodb:Query',
  'dynamodb:ConditionCheckItem',
] as const;

/** What `challenge-processor` receives, and nothing else (data-model.md section 13). */
export interface ChallengeProcessorDependencies {
  /** The `teampulse` bus it publishes to. */
  readonly bus: IEventBus;
  /** `challenge-progress`. */
  readonly progressTable: ITable;
}

/** `challenge-processor`, with its own dead-letter queue and log group. */
export class ChallengeProcessor extends Construct {
  /** The function, its dead-letter queue, log group and role. */
  readonly consumer: ConsumerFunction;

  /** Creates the consumer from its dependencies only. */
  constructor(scope: Construct, id: string, deps: ChallengeProcessorDependencies, runtime: LambdaRuntimeName) {
    super(scope, id);
    this.consumer = new ConsumerFunction(this, 'Consumer', {
      functionName: 'challenge-processor',
      entry: CHALLENGE_PROCESSOR_ENTRY,
      runtime,
      environment: {
        EVENT_BUS_NAME: deps.bus.eventBusName,
        CHALLENGE_PROCESSOR_TABLE_NAME: deps.progressTable.tableName,
      },
      deadLetterQueueSetting: 'CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL',
      statements: [
        new PolicyStatement({ actions: [...TABLE_ACTIONS], resources: [deps.progressTable.tableArn] }),
        new PolicyStatement({ actions: ['events:PutEvents'], resources: [deps.bus.eventBusArn] }),
      ],
    });
  }
}
