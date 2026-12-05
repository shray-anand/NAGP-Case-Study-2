// The ten alarms of data-model.md section 10 (system design section 6, R12, SC-007): exactly the free
// tier's ten alarm metrics. Missing data is not breaching, so an idle deployment stays green.
import { Duration } from 'aws-cdk-lib';
import { Alarm, ComparisonOperator, Metric, TreatMissingData, type IMetric } from 'aws-cdk-lib/aws-cloudwatch';
import { HttpCodeTarget, type IApplicationLoadBalancer } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import { Construct } from 'constructs';
import { alarmName } from '../../config/names.ts';

/** What the alarms watch. */
export interface AlarmsProps {
  /** The ALB, for latency and target 5xx. */
  readonly loadBalancer: IApplicationLoadBalancer;
  /** `notification`, for its depth. */
  readonly notificationQueue: IQueue;
  /** The four dead-letter queues by owner: `streak-processor`, …, `notification`. */
  readonly deadLetterQueues: ReadonlyMap<string, IQueue>;
  /** `TeamPulse` `AuthFailures`. */
  readonly authFailures: IMetric;
  /** `TeamPulse` `ServiceRestarts`. */
  readonly serviceRestarts: IMetric;
}

/** One alarm and the kind it belongs to, for the dashboard's rows. */
export interface NamedAlarm {
  /** The alarm kind of system design section 6. */
  readonly kind: 'latency' | 'api-failures' | 'auth-failures' | 'queue-depth' | 'dead-letters' | 'lambda-errors' | 'restarts';
  /** The alarm. */
  readonly alarm: Alarm;
}

/** The ten alarms. */
export class Alarms extends Construct {
  /** Every alarm with its kind, in the order of data-model.md section 10. */
  readonly all: readonly NamedAlarm[];

  /** Creates the alarms. */
  constructor(scope: Construct, id: string, props: AlarmsProps) {
    super(scope, id);
    const alarms: NamedAlarm[] = [];
    const add = (kind: NamedAlarm['kind'], name: string, metric: IMetric, threshold: number, evaluationPeriods = 1, datapointsToAlarm?: number, above = false) => {
      alarms.push({
        kind,
        alarm: new Alarm(this, name, {
          alarmName: name,
          metric,
          threshold,
          evaluationPeriods,
          datapointsToAlarm,
          comparisonOperator: above ? ComparisonOperator.GREATER_THAN_THRESHOLD : ComparisonOperator.GREATER_THAN_OR_EQUAL_TO_THRESHOLD,
          treatMissingData: TreatMissingData.NOT_BREACHING,
        }),
      });
    };

    add('latency', alarmName('alb-latency-p95'),
      props.loadBalancer.metrics.targetResponseTime({ statistic: 'p95', period: Duration.minutes(1) }), 2, 5, 3, true);
    add('api-failures', alarmName('api-5xx'),
      props.loadBalancer.metrics.httpCodeTarget(HttpCodeTarget.TARGET_5XX_COUNT, { statistic: 'Sum', period: Duration.minutes(5) }), 5);
    add('auth-failures', alarmName('auth-failures'), props.authFailures, 20);
    add('queue-depth', alarmName('notification-queue-depth'),
      props.notificationQueue.metricApproximateNumberOfMessagesVisible({ statistic: 'Maximum', period: Duration.minutes(5) }), 100, 2);
    for (const [owner, queue] of props.deadLetterQueues) {
      // One alarm per dead-letter queue, so the alarm names the failing consumer (D22).
      add('dead-letters', alarmName('dlq', owner),
        queue.metricApproximateNumberOfMessagesVisible({ statistic: 'Maximum', period: Duration.minutes(1) }), 1);
    }
    // Account-wide, one metric instead of one alarm per function (free tier, R12).
    add('lambda-errors', alarmName('lambda-errors'),
      new Metric({ namespace: 'AWS/Lambda', metricName: 'Errors', statistic: 'Sum', period: Duration.minutes(5) }), 1);
    add('restarts', alarmName('service-restarts'), props.serviceRestarts, 1);
    this.all = alarms;
  }
}
