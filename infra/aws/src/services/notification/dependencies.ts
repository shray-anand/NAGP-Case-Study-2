// What the Notification worker receives from the other stacks, and nothing else (data-model.md
// section 13, FR-053). It creates its own entry log group (notification-log.ts).
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import type { ServiceRuntime } from '../service-runtime.ts';

/** The worker's dependencies: its queue, its dead-letter queue and its table. */
export interface NotificationDependencies {
  /** The cluster, subnets, security group, image and public-address flag. */
  readonly runtime: ServiceRuntime;
  /** `notification`, which it long-polls (D28). */
  readonly queue: IQueue;
  /** `notification-dlq`, where it moves never-retry messages. */
  readonly deadLetterQueue: IQueue;
  /** `notification-reminders` (D26). */
  readonly remindersTable: ITable;
}
