// The Eventing stack (D30, R10): the bus, the notification queues, the three Lambdas from their
// services' folders, one rule per routing.json entry and one per schedules.json entry.
import { CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import type { IFunction } from 'aws-cdk-lib/aws-lambda';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import type { Construct } from 'constructs';
import type { ConsumerFunction } from '../building-blocks/consumer-function.ts';
import { QUEUE_NAMES, TABLE_NAMES, type FunctionName } from '../config/names.ts';
import type { LambdaRuntimeName } from '../config/settings.ts';
import type { RoutingRule, ScheduleEntry } from '../config/shared-files.ts';
import { TeamPulseEventBus } from '../platform/events/event-bus.ts';
import { NotificationQueues } from '../platform/events/queues.ts';
import { RoutingRules } from '../platform/events/routing-rules.ts';
import { Schedules } from '../platform/events/schedules.ts';
import { ChallengeProcessor } from '../services/challenge/challenge-processor.ts';
import { AnalyticsAggregator } from '../services/insight/analytics-aggregator.ts';
import { StreakProcessor } from '../services/tracking/streak-processor.ts';
import type { DataStack } from './data-stack.ts';

/** The Eventing stack's inputs. */
export interface EventingStackProps extends StackProps {
  /** The tables the consumers write. */
  readonly data: Pick<DataStack, 'table'>;
  /** The entries of `routing.json`. */
  readonly routing: readonly RoutingRule[];
  /** The entries of `schedules.json`. */
  readonly schedules: readonly ScheduleEntry[];
  /** Expression overrides (`schedule:<name>`). */
  readonly scheduleExpressions: Readonly<Record<string, string>>;
  /** The consumers' runtime (R1). */
  readonly lambdaRuntime: LambdaRuntimeName;
}

/** `TeamPulse-Eventing`. */
export class EventingStack extends Stack {
  /** The `teampulse` bus. */
  readonly bus: IEventBus;
  /** `notification`. */
  readonly notificationQueue: IQueue;
  /** `notification-dlq`. */
  readonly notificationDeadLetterQueue: IQueue;
  /** The three consumers by name. */
  readonly consumers: ReadonlyMap<FunctionName, ConsumerFunction>;

  /** Composes the event flow (FR-026 to FR-029). */
  constructor(scope: Construct, id: string, props: EventingStackProps) {
    super(scope, id, props);
    const bus = new TeamPulseEventBus(this, 'EventBus').bus;
    const queues = new NotificationQueues(this, 'NotificationQueues');
    this.bus = bus;
    this.notificationQueue = queues.queue;
    this.notificationDeadLetterQueue = queues.deadLetterQueue;

    const streaks = new StreakProcessor(this, 'StreakProcessor', {
      bus,
      streaksTable: props.data.table(TABLE_NAMES.trackingStreaks),
    }, props.lambdaRuntime);
    const challenges = new ChallengeProcessor(this, 'ChallengeProcessor', {
      bus,
      progressTable: props.data.table(TABLE_NAMES.challengeProgress),
    }, props.lambdaRuntime);
    const analytics = new AnalyticsAggregator(this, 'AnalyticsAggregator', {
      busName: bus.eventBusName,
      userDailyTable: props.data.table(TABLE_NAMES.insightUserDaily),
      teamDailyTable: props.data.table(TABLE_NAMES.insightTeamDaily),
    }, props.lambdaRuntime);
    this.consumers = new Map<FunctionName, ConsumerFunction>([
      ['streak-processor', streaks.consumer],
      ['challenge-processor', challenges.consumer],
      ['analytics-aggregator', analytics.consumer],
    ]);

    const targetQueues = new Map<string, IQueue>([[QUEUE_NAMES.notification, queues.queue]]);
    new RoutingRules(this, 'RoutingRules', {
      bus,
      rules: props.routing,
      functions: new Map<string, IFunction>([...this.consumers].map(([name, c]) => [name, c.function])),
      queues: targetQueues,
    });
    new Schedules(this, 'Schedules', {
      schedules: props.schedules,
      expressions: props.scheduleExpressions,
      queues: targetQueues,
    });

    new CfnOutput(this, 'NotificationQueueUrl', { value: queues.queue.queueUrl });
  }
}
