// The `TeamPulse` dashboard (R12, FR-041): one row per alarm kind, then ECS CPU and memory per
// service and Lambda invocations and durations.
import { AlarmWidget, Dashboard, GraphWidget, type IWidget } from 'aws-cdk-lib/aws-cloudwatch';
import type { IFunction } from 'aws-cdk-lib/aws-lambda';
import { Construct } from 'constructs';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { DASHBOARD_NAME } from '../../config/names.ts';
import type { NamedAlarm } from './alarms.ts';

/** What the dashboard shows. */
export interface OperationsDashboardProps {
  /** The ten alarms. */
  readonly alarms: readonly NamedAlarm[];
  /** The six services. */
  readonly services: readonly TeamPulseService[];
  /** The three consumers. */
  readonly functions: readonly IFunction[];
}

/** The dashboard. */
export class OperationsDashboard extends Construct {
  /** The dashboard `TeamPulse`. */
  readonly dashboard: Dashboard;

  /** Creates the dashboard. */
  constructor(scope: Construct, id: string, props: OperationsDashboardProps) {
    super(scope, id);
    this.dashboard = new Dashboard(this, 'Dashboard', { dashboardName: DASHBOARD_NAME });
    const kinds = [...new Set(props.alarms.map((a) => a.kind))];
    for (const kind of kinds) {
      const row: IWidget[] = props.alarms
        .filter((a) => a.kind === kind)
        .map((a) => new AlarmWidget({ alarm: a.alarm, title: a.alarm.alarmName, width: 6, height: 5 }));
      this.dashboard.addWidgets(...row);
    }
    this.dashboard.addWidgets(
      new GraphWidget({ title: 'ECS CPU %', width: 12, left: props.services.map((s) => s.service.metricCpuUtilization({ label: s.name })) }),
      new GraphWidget({ title: 'ECS memory %', width: 12, left: props.services.map((s) => s.service.metricMemoryUtilization({ label: s.name })) }),
    );
    this.dashboard.addWidgets(
      new GraphWidget({ title: 'Lambda invocations', width: 12, left: props.functions.map((f) => f.metricInvocations()) }),
      new GraphWidget({ title: 'Lambda duration (p95)', width: 12, left: props.functions.map((f) => f.metricDuration({ statistic: 'p95' })) }),
    );
  }
}
