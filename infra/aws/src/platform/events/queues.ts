// The Notification worker's queue and its dead-letter queue, as elasticmq.conf declares them
// (data-model.md section 9, D28, R10). SSE-SQS, which EventBridge can write to without a key policy.
import { Duration, RemovalPolicy } from 'aws-cdk-lib';
import { Queue, QueueEncryption } from 'aws-cdk-lib/aws-sqs';
import { Construct } from 'constructs';
import { QUEUE_NAMES } from '../../config/names.ts';
import { QUEUE_SETTINGS, type QueueSettings } from '../../config/shared-files.ts';

/** `notification` and `notification-dlq`. */
export class NotificationQueues extends Construct {
  /** `notification`, which routing rules and schedules write to. */
  readonly queue: Queue;
  /** `notification-dlq`, after 5 receives or at once for an invalid message. */
  readonly deadLetterQueue: Queue;

  /** Creates both queues. */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    this.deadLetterQueue = queue(this, 'DeadLetterQueue', QUEUE_SETTINGS[QUEUE_NAMES.notificationDeadLetter]!);
    const settings = QUEUE_SETTINGS[QUEUE_NAMES.notification]!;
    this.queue = queue(this, 'Queue', settings, {
      queue: this.deadLetterQueue,
      maxReceiveCount: settings.deadLetter!.maxReceiveCount,
    });
  }
}

function queue(scope: Construct, id: string, settings: QueueSettings, deadLetterQueue?: { queue: Queue; maxReceiveCount: number }): Queue {
  return new Queue(scope, id, {
    queueName: settings.name,
    encryption: QueueEncryption.SQS_MANAGED,
    visibilityTimeout: Duration.seconds(settings.visibilityTimeoutSeconds),
    receiveMessageWaitTime: Duration.seconds(settings.receiveWaitSeconds),
    retentionPeriod: Duration.days(settings.retentionDays),
    deadLetterQueue,
    removalPolicy: RemovalPolicy.DESTROY,
  });
}
