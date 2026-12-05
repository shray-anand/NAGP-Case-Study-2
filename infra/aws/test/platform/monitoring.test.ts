// Monitoring (FR-037 to FR-039, data-model.md section 10, R12, T083): ten alarms, the AuthFailures and
// ServiceRestarts filters, the task-stop rule, the dashboard and the correlation query.
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp } from '../helpers.ts';

/** Section 10: name, namespace, metric, statistic, period, threshold, operator, periods, datapoints. */
const ALARMS = [
  ['teampulse-alb-latency-p95', 'AWS/ApplicationELB', 'TargetResponseTime', 'p95', 60, 2, 'GreaterThanThreshold', 5, 3],
  ['teampulse-api-5xx', 'AWS/ApplicationELB', 'HTTPCode_Target_5XX_Count', 'Sum', 300, 5, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-auth-failures', 'TeamPulse', 'AuthFailures', 'Sum', 300, 20, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-notification-queue-depth', 'AWS/SQS', 'ApproximateNumberOfMessagesVisible', 'Maximum', 300, 100, 'GreaterThanOrEqualToThreshold', 2, undefined],
  ['teampulse-dlq-streak-processor', 'AWS/SQS', 'ApproximateNumberOfMessagesVisible', 'Maximum', 60, 1, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-dlq-challenge-processor', 'AWS/SQS', 'ApproximateNumberOfMessagesVisible', 'Maximum', 60, 1, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-dlq-analytics-aggregator', 'AWS/SQS', 'ApproximateNumberOfMessagesVisible', 'Maximum', 60, 1, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-dlq-notification', 'AWS/SQS', 'ApproximateNumberOfMessagesVisible', 'Maximum', 60, 1, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-lambda-errors', 'AWS/Lambda', 'Errors', 'Sum', 300, 1, 'GreaterThanOrEqualToThreshold', 1, undefined],
  ['teampulse-service-restarts', 'TeamPulse', 'ServiceRestarts', 'Sum', 300, 1, 'GreaterThanOrEqualToThreshold', 1, undefined],
] as const;

/** The queue each queue alarm watches, by the Eventing output it imports. */
const ALARM_QUEUES: Record<string, RegExp> = {
  'teampulse-notification-queue-depth': /NotificationQueuesQueue[0-9A-F]{8}QueueName/,
  'teampulse-dlq-streak-processor': /StreakProcessorConsumerDeadLetterQueue/,
  'teampulse-dlq-challenge-processor': /ChallengeProcessorConsumerDeadLetterQueue/,
  'teampulse-dlq-analytics-aggregator': /AnalyticsAggregatorConsumerDeadLetterQueue/,
  'teampulse-dlq-notification': /NotificationQueuesDeadLetterQueue/,
};

let monitoring: Template;

before(() => {
  monitoring = synthApp().templates.monitoring;
});

describe('monitoring', () => {
  it('has exactly the ten alarms of section 10, missing data not breaching', () => {
    const alarms = resourcesOf(monitoring, 'AWS::CloudWatch::Alarm').map(([, a]) => a.Properties!);
    assert.equal(alarms.length, 10);
    for (const [name, namespace, metric, statistic, period, threshold, operator, evaluation, datapoints] of ALARMS) {
      const alarm = alarms.find((a) => a.AlarmName === name);
      assert.ok(alarm, name);
      assert.equal(alarm.Namespace, namespace, name);
      assert.equal(alarm.MetricName, metric, name);
      assert.equal(alarm.Statistic ?? alarm.ExtendedStatistic, statistic, name);
      assert.equal(alarm.Period, period, name);
      assert.equal(alarm.Threshold, threshold, name);
      assert.equal(alarm.ComparisonOperator, operator, name);
      assert.equal(alarm.EvaluationPeriods, evaluation, name);
      assert.equal(alarm.DatapointsToAlarm, datapoints, name);
      assert.equal(alarm.TreatMissingData, 'notBreaching', name);
      if (name in ALARM_QUEUES) {
        assert.match(JSON.stringify(alarm.Dimensions), ALARM_QUEUES[name]!, name);
      }
    }
    for (const name of ['teampulse-alb-latency-p95', 'teampulse-api-5xx']) {
      assert.match(JSON.stringify(alarms.find((a) => a.AlarmName === name)!.Dimensions), /"Name":"LoadBalancer"/, name);
    }
    for (const name of ['teampulse-auth-failures', 'teampulse-lambda-errors', 'teampulse-service-restarts']) {
      assert.equal(alarms.find((a) => a.AlarmName === name)!.Dimensions, undefined, `${name} is account-wide`);
    }
  });

  it('counts auth failures on each of the five public services\' log groups', () => {
    const filters = resourcesOf(monitoring, 'AWS::Logs::MetricFilter')
      .map(([, f]) => f.Properties!)
      .filter((f) => (f.MetricTransformations as { MetricName: string }[])[0]!.MetricName === 'AuthFailures');
    assert.equal(filters.length, 5);
    const groups = filters.map((f) => {
      assert.equal(f.FilterPattern, '{ $.eventName = "auth_failed" }');
      assert.deepEqual(f.MetricTransformations, [{ MetricName: 'AuthFailures', MetricNamespace: 'TeamPulse', MetricValue: '1' }]);
      return /PublishOutputRef(\w+?)DeploymentLogs/.exec(JSON.stringify(f.LogGroupName))![1];
    });
    assert.deepEqual(groups.sort(), ['Challenge', 'Habit', 'Identity', 'Insight', 'Tracking']);
  });

  it('records the cluster\'s stopped tasks in /teampulse/ecs/task-stops and counts them', () => {
    const [groupId] = resourcesOf(monitoring, 'AWS::Logs::LogGroup').find(([, g]) => g.Properties!.LogGroupName === '/teampulse/ecs/task-stops')!;
    const [, rule] = resourcesOf(monitoring, 'AWS::Events::Rule').find(([, r]) => r.Properties!.Name === 'teampulse-ecs-task-stops')!;
    const p = rule.Properties!;
    assert.equal(p.EventBusName, undefined, 'on the default bus');
    const pattern = p.EventPattern as { source: string[]; 'detail-type': string[]; detail: Record<string, unknown> };
    assert.deepEqual(pattern.source, ['aws.ecs']);
    assert.deepEqual(pattern['detail-type'], ['ECS Task State Change']);
    assert.deepEqual(pattern.detail.lastStatus, ['STOPPED']);
    assert.deepEqual(pattern.detail.stopCode, ['EssentialContainerExited', 'TaskFailedToStart']);
    assert.match(JSON.stringify(pattern.detail.clusterArn), /TeamPulse-Services.*Cluster/);
    assert.match(JSON.stringify((p.Targets as { Arn: unknown }[])[0]!.Arn), new RegExp(`log-group:",\\{"Ref":"${groupId}"\\}`));
    monitoring.hasResourceProperties('AWS::Logs::ResourcePolicy', { PolicyName: 'teampulse-ecs-task-stops' });
    monitoring.hasResourceProperties('AWS::Logs::MetricFilter', {
      LogGroupName: { Ref: groupId },
      MetricTransformations: [{ MetricName: 'ServiceRestarts', MetricNamespace: 'TeamPulse', MetricValue: '1' }],
    });
  });

  it('puts every alarm on the dashboard', () => {
    const [, dashboard] = resourcesOf(monitoring, 'AWS::CloudWatch::Dashboard')[0]!;
    assert.equal(dashboard.Properties!.DashboardName, 'TeamPulse');
    const body = JSON.stringify(dashboard.Properties!.DashboardBody);
    for (const [alarmId] of resourcesOf(monitoring, 'AWS::CloudWatch::Alarm')) {
      assert.ok(body.includes(`"${alarmId}"`), `${alarmId} is not on the dashboard`);
    }
    monitoring.hasOutput('DashboardUrl', {});
  });

  it('saves "Follow a correlation ID" over the service, consumer and notification log groups', () => {
    const [, query] = resourcesOf(monitoring, 'AWS::Logs::QueryDefinition')[0]!;
    assert.equal(query.Properties!.Name, 'Follow a correlation ID');
    const groups = JSON.stringify(query.Properties!.LogGroupNames);
    for (const service of ['Identity', 'Habit', 'Tracking', 'Challenge', 'Insight', 'Notification']) {
      assert.match(groups, new RegExp(`${service}DeploymentLogs`), service);
    }
    for (const consumer of ['StreakProcessor', 'ChallengeProcessor', 'AnalyticsAggregator']) {
      assert.match(groups, new RegExp(`${consumer}ConsumerLogs`), consumer);
    }
    assert.match(groups, /NotificationLogEntries/);
    assert.match(String(query.Properties!.QueryString), /correlationId/);
  });

  it('keeps every log group 7 days', () => {
    for (const [id, group] of resourcesOf(monitoring, 'AWS::Logs::LogGroup')) {
      assert.equal(group.Properties!.RetentionInDays, 7, id);
    }
  });
});
