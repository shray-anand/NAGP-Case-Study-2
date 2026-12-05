// The notification entries' log group, `/teampulse/notifications` (D27, R12): written only by the
// worker's task role, read by no role.
import { RemovalPolicy } from 'aws-cdk-lib';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { NOTIFICATION_LOG_GROUP } from '../../config/names.ts';

/** Where each notification is delivered as one structured entry. */
export class NotificationLog extends Construct {
  /** The log group. */
  readonly logGroup: LogGroup;

  /** Creates the log group, 7 days, deleted with the stack. */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    this.logGroup = new LogGroup(this, 'Entries', {
      logGroupName: NOTIFICATION_LOG_GROUP,
      retention: RetentionDays.ONE_WEEK,
      removalPolicy: RemovalPolicy.DESTROY,
    });
  }
}
