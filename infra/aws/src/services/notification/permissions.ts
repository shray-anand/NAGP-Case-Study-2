// The worker's roles (data-model.md section 8 Notification rows, R11): its queue, its dead-letter
// queue, its table, and writing (never reading) the entry log group.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import { Construct } from 'constructs';
import { TaskRoles } from '../../building-blocks/task-roles.ts';

/** What the worker's task role reaches. */
export interface NotificationResources {
  /** `notification`. */
  readonly queue: IQueue;
  /** `notification-dlq`. */
  readonly deadLetterQueue: IQueue;
  /** `notification-reminders`. */
  readonly remindersTable: ITable;
  /** `/teampulse/notifications`. */
  readonly entries: ILogGroup;
}

/** The worker's execution and task roles. */
export class NotificationPermissions extends Construct {
  /** The roles. */
  readonly roles: TaskRoles;

  /** Creates the roles with exactly the worker's calls. */
  constructor(scope: Construct, id: string, resources: NotificationResources) {
    super(scope, id);
    this.roles = new TaskRoles(this, 'Roles', 'notification', [
      new PolicyStatement({
        actions: ['sqs:ReceiveMessage', 'sqs:DeleteMessage', 'sqs:ChangeMessageVisibility'],
        resources: [resources.queue.queueArn],
      }),
      new PolicyStatement({ actions: ['sqs:SendMessage'], resources: [resources.deadLetterQueue.queueArn] }),
      new PolicyStatement({
        actions: ['dynamodb:GetItem', 'dynamodb:PutItem', 'dynamodb:UpdateItem', 'dynamodb:DeleteItem', 'dynamodb:Query'],
        resources: [resources.remindersTable.tableArn],
      }),
      new PolicyStatement({
        actions: ['logs:CreateLogStream', 'logs:PutLogEvents'],
        resources: [resources.entries.logGroupArn],
      }),
    ]);
  }
}
