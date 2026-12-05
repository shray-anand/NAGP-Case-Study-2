// The `AuthFailures` metric (R12): one metric filter on each public service's log group for the
// catalog event `auth_failed`, which TeamPulseJsonFormatter writes as `eventName`.
import { Duration } from 'aws-cdk-lib';
import { Metric } from 'aws-cdk-lib/aws-cloudwatch';
import { FilterPattern, MetricFilter } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { METRIC_NAMESPACE } from '../../config/names.ts';

/** The metric's name. */
export const AUTH_FAILURES_METRIC = 'AuthFailures';

/** The filter pattern: a catalog event named `auth_failed`. */
export const AUTH_FAILED_PATTERN = FilterPattern.stringValue('$.eventName', '=', 'auth_failed');

/** One filter per public service, all counting into one metric. */
export class AuthFailureFilters extends Construct {
  /** The summed metric the alarm and the dashboard read. */
  readonly metric: Metric;

  /** Adds a filter to the log group of each service behind the ALB. */
  constructor(scope: Construct, id: string, services: readonly TeamPulseService[]) {
    super(scope, id);
    for (const service of services.filter((s) => s.targetGroup !== undefined)) {
      new MetricFilter(this, service.name, {
        logGroup: service.logGroup,
        filterPattern: AUTH_FAILED_PATTERN,
        metricNamespace: METRIC_NAMESPACE,
        metricName: AUTH_FAILURES_METRIC,
        metricValue: '1',
      });
    }
    this.metric = new Metric({
      namespace: METRIC_NAMESPACE,
      metricName: AUTH_FAILURES_METRIC,
      statistic: 'Sum',
      period: Duration.minutes(5),
    });
  }
}
