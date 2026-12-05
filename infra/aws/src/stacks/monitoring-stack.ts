// The Monitoring stack (D30, R12): metric filters, the task-stop rule, the ten alarms, the dashboard
// and the saved correlation query, reading the services, the queues and the Lambdas.
import { Aws, CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { IApplicationLoadBalancer } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import type { Construct } from 'constructs';
import type { ConsumerFunction } from '../building-blocks/consumer-function.ts';
import type { TeamPulseService } from '../building-blocks/teampulse-service.ts';
import { DASHBOARD_NAME } from '../config/names.ts';
import { Alarms } from '../platform/monitoring/alarms.ts';
import { CorrelationQuery } from '../platform/monitoring/correlation-query.ts';
import { OperationsDashboard } from '../platform/monitoring/dashboard.ts';
import { AuthFailureFilters } from '../platform/monitoring/metric-filters.ts';
import { TaskStopEvents } from '../platform/monitoring/task-stop-events.ts';

/** The Monitoring stack's inputs. */
export interface MonitoringStackProps extends StackProps {
  /** The six services. */
  readonly services: readonly TeamPulseService[];
  /** The ALB. */
  readonly loadBalancer: IApplicationLoadBalancer;
  /** The cluster's ARN, for the task-stop rule. */
  readonly clusterArn: string;
  /** `notification`. */
  readonly notificationQueue: IQueue;
  /** `notification-dlq`. */
  readonly notificationDeadLetterQueue: IQueue;
  /** The three consumers by name. */
  readonly consumers: ReadonlyMap<string, ConsumerFunction>;
  /** `/teampulse/notifications`, searched by the correlation query. */
  readonly notificationEntries: ILogGroup;
}

/** `TeamPulse-Monitoring`. */
export class MonitoringStack extends Stack {
  /** Composes the observability pieces and outputs `DashboardUrl`. */
  constructor(scope: Construct, id: string, props: MonitoringStackProps) {
    super(scope, id, props);
    const authFailures = new AuthFailureFilters(this, 'AuthFailures', props.services);
    const taskStops = new TaskStopEvents(this, 'TaskStops', props.clusterArn);

    const deadLetterQueues = new Map<string, IQueue>([...props.consumers].map(([name, c]) => [name, c.deadLetterQueue]));
    deadLetterQueues.set('notification', props.notificationDeadLetterQueue);
    const alarms = new Alarms(this, 'Alarms', {
      loadBalancer: props.loadBalancer,
      notificationQueue: props.notificationQueue,
      deadLetterQueues,
      authFailures: authFailures.metric,
      serviceRestarts: taskStops.metric,
    });

    const consumers = [...props.consumers.values()];
    new OperationsDashboard(this, 'Dashboard', {
      alarms: alarms.all,
      services: props.services,
      functions: consumers.map((c) => c.function),
    });
    new CorrelationQuery(this, 'CorrelationQuery', [
      ...props.services.map((s) => s.logGroup),
      ...consumers.map((c) => c.logGroup),
      props.notificationEntries,
    ]);

    new CfnOutput(this, 'DashboardUrl', {
      value: `https://${Aws.REGION}.console.aws.amazon.com/cloudwatch/home?region=${Aws.REGION}#dashboards:name=${DASHBOARD_NAME}`,
    });
  }
}
