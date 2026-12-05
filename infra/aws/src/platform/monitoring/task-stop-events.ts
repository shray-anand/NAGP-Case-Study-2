// The `ServiceRestarts` metric (R12): an EventBridge rule on the default bus records the cluster's
// tasks that stopped on their own in `/teampulse/ecs/task-stops`, and a metric filter counts them.
import { ArnFormat, Duration, RemovalPolicy, Stack } from 'aws-cdk-lib';
import { Metric } from 'aws-cdk-lib/aws-cloudwatch';
import { Rule } from 'aws-cdk-lib/aws-events';
import { PolicyStatement, ServicePrincipal } from 'aws-cdk-lib/aws-iam';
import { FilterPattern, LogGroup, MetricFilter, ResourcePolicy, RetentionDays } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { METRIC_NAMESPACE, TASK_STOPS_LOG_GROUP, TASK_STOPS_RULE_NAME } from '../../config/names.ts';

/** The metric's name. */
export const SERVICE_RESTARTS_METRIC = 'ServiceRestarts';

/** The stop codes that count: a rolling deployment stops tasks with `ServiceSchedulerInitiated`, which doesn't. */
export const RESTART_STOP_CODES = ['EssentialContainerExited', 'TaskFailedToStart'] as const;

/** The rule, its log group and the metric filter. */
export class TaskStopEvents extends Construct {
  /** The summed metric the alarm and the dashboard read. */
  readonly metric: Metric;
  /** `/teampulse/ecs/task-stops`. */
  readonly logGroup: LogGroup;

  /** Records stopped tasks of the cluster with the given ARN. */
  constructor(scope: Construct, id: string, clusterArn: string) {
    super(scope, id);
    this.logGroup = new LogGroup(this, 'Logs', {
      logGroupName: TASK_STOPS_LOG_GROUP,
      retention: RetentionDays.ONE_WEEK,
      removalPolicy: RemovalPolicy.DESTROY,
    });
    // A native resource policy rather than the CloudWatchLogGroup target, whose custom resource
    // brings a Lambda, a wildcard logs:PutResourcePolicy grant and a retained log group (R11, R13).
    const policy = new ResourcePolicy(this, 'EventBridgeWrites', {
      resourcePolicyName: TASK_STOPS_RULE_NAME,
      policyStatements: [
        new PolicyStatement({
          principals: [new ServicePrincipal('events.amazonaws.com'), new ServicePrincipal('delivery.logs.amazonaws.com')],
          actions: ['logs:CreateLogStream', 'logs:PutLogEvents'],
          resources: [this.logGroup.logGroupArn],
        }),
      ],
    });
    const target = Stack.of(this).formatArn({
      service: 'logs',
      resource: 'log-group',
      arnFormat: ArnFormat.COLON_RESOURCE_NAME,
      resourceName: this.logGroup.logGroupName,
    });
    const rule = new Rule(this, 'Rule', {
      ruleName: TASK_STOPS_RULE_NAME,
      eventPattern: {
        source: ['aws.ecs'],
        detailType: ['ECS Task State Change'],
        detail: { clusterArn: [clusterArn], lastStatus: ['STOPPED'], stopCode: [...RESTART_STOP_CODES] },
      },
      targets: [{ bind: () => ({ arn: target }) }],
    });
    rule.node.addDependency(policy);
    new MetricFilter(this, 'Restarts', {
      logGroup: this.logGroup,
      filterPattern: FilterPattern.stringValue('$.detail.lastStatus', '=', 'STOPPED'),
      metricNamespace: METRIC_NAMESPACE,
      metricName: SERVICE_RESTARTS_METRIC,
      metricValue: '1',
    });
    this.metric = new Metric({
      namespace: METRIC_NAMESPACE,
      metricName: SERVICE_RESTARTS_METRIC,
      statistic: 'Sum',
      period: Duration.minutes(5),
    });
  }
}
