// The worker's container configuration (data-model.md section 6.1 Notification column); it has no
// secrets (section 6.2) and delivers entries to CloudWatch Logs (D27).
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import type { Construct } from 'constructs';
import { baseEnvironment } from '../shared-environment.ts';
import type { NotificationDependencies } from './dependencies.ts';

/** The worker's plain settings; `entries` is the log group notification-log.ts creates. */
export function notificationEnvironment(
  scope: Construct,
  deps: NotificationDependencies,
  entries: ILogGroup,
): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    Queue__Url: deps.queue.queueUrl,
    Queue__DeadLetterUrl: deps.deadLetterQueue.queueUrl,
    Reminders__TableName: deps.remindersTable.tableName,
    NotificationLog__Target: 'cloudwatch',
    NotificationLog__LogGroupName: entries.logGroupName,
  };
}
